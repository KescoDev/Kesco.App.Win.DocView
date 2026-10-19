using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Выполняемый исходный RPC изображения реального сохранения и разрешённые чтения без записи файловой системы и подмены имитатором.</summary>
/// <remarks>DataAccess owns finite connection/command lifetimes. Each dispatch rechecks current facts, then calls
/// the original unqualified procedure exactly once without an enclosing transaction. Server-owned timestamps,
/// audit, replication, notifications and master file movement remain in the original procedure.</remarks>
public sealed class SqlNativeDocumentSaveRepository(INonTransactionalDatabaseExecutor database,
    INonQueryDatabaseExecutor procedures, IOriginalArchiveDiscoveryExecutor discovery, string machineName) : INativeDocumentSaveRepository
{
    private readonly SqlDocumentPropertyStore properties = new(database);
    private readonly SqlDocumentCreationFactsReader creation = new(database);
    private readonly SqlDocumentContentReader content = new(database, machineName);

    /// <inheritdoc />
    public async Task<IReadOnlyList<NativeDocumentSaveArchive>> DiscoverArchivesAsync(int actorId, CancellationToken token)
    {
        if (actorId <= 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        var actors = await database.QueryAsync<int>("Save.Native.DiscoveryActor", """
            SELECT TOP (2) КодСотрудника
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ();
            """, null, token).ConfigureAwait(false);
        if (actors.Count != 1 || actors[0] != actorId) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var rows = await discovery.DiscoverLocalArchivesAsync<DiscoveryRow>(32, token).ConfigureAwait(false);
        if (rows.Any(row => row.КодАрхиваИзображений <= 0) || rows.Select(row => row.КодАрхиваИзображений).Distinct().Count() != rows.Count)
            throw new InvalidDataException("Invalid original archive discovery.");
        var archives = new List<NativeDocumentSaveArchive>();
        foreach (var row in rows)
        {
            var current = await ReadArchiveAsync(row.КодАрхиваИзображений, actorId, token).ConfigureAwait(false);
            if (current is { LocalNetworkMatched: true }) archives.Add(current);
        }
        return archives.AsReadOnly();
    }

    private sealed class DiscoveryRow
    {
        public int КодАрхиваИзображений { get; init; }
    }

    /// <inheritdoc />
    public async Task<NativeDocumentSaveArchive?> ReadArchiveAsync(int archiveId, int actorId, CancellationToken token)
    {
        if (archiveId <= 0 || actorId <= 0) throw new ArgumentOutOfRangeException(nameof(archiveId));
        var rows = await database.QueryAsync<ArchiveRow>("Save.Native.Archive", """
            IF (
                SELECT COUNT (*)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()) <> 1
            RETURN;
            IF NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()
                AND КодСотрудника = @ActorId)
            RETURN;
            DECLARE @Addresses varchar (160);
            EXEC master.dbo.sp_GetIP @Addresses OUTPUT;
            SELECT TOP (2) a.КодАрхиваИзображений ArchiveId,
            @ActorId ActorId,
            a.Сервер Server,
            a.ЛокальныйПуть LocalRoot,
            a.СетевойПуть NetworkRoot,
            CONVERT (bit, CASE WHEN EXISTS (
                    SELECT 1
                    FROM АрхивыИзображенийЛокальные n
                    WHERE n.КодАрхиваИзображений = a.КодАрхиваИзображений
                    AND @Addresses LIKE '% ' + n.Net + '.%') THEN 1
                ELSE 0
                END) LocalNetworkMatched
            FROM АрхивыИзображений a
            WHERE a.КодАрхиваИзображений = @ArchiveId;
            """, new { ArchiveId = archiveId, ActorId = actorId }, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        if (rows.Count != 1 || rows[0].ArchiveId != archiveId || rows[0].ActorId != actorId ||
            string.IsNullOrWhiteSpace(rows[0].Server) || string.IsNullOrWhiteSpace(rows[0].LocalRoot) || string.IsNullOrWhiteSpace(rows[0].NetworkRoot))
            throw new InvalidDataException("Invalid native archive observation.");
        var row = rows[0];
        return new(row.ArchiveId, row.ActorId, row.Server, row.LocalRoot, row.NetworkRoot, row.LocalNetworkMatched);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); token.ThrowIfCancellationRequested();
        DocumentSaveAdmission Refuse(DocumentSaveIssue issue) => new(issue, false, false, [], DocumentSaveBackend.NativeArchive);
        if (request.DestinationOrigin is SimulatorDocumentContext ||
            request.Source.CapturedEditingBaseline()?.Origin is SimulatorDocumentContext ||
            request.Source.CapturedAcquisition()?.Capture.Facts.Origin is SimulatorDocumentContext ||
            request.Source is PreparedRemainderDocumentSaveSource)
            return Refuse(DocumentSaveIssue.Denied);
        if (request.Source.CapturedEditingBaseline() is { } source)
        {
            // Полномочия подготовленного графа не могут пережить исходную версию источника или документа.
            var before = await properties.ReadAsync(source.Origin, source.Image.DocumentId, token).ConfigureAwait(false);
            var images = await content.ReadAsync(source.Origin, source.Image.DocumentId, token).ConfigureAwait(false);
            var after = await properties.ReadAsync(source.Origin, source.Image.DocumentId, token).ConfigureAwait(false);
            if (before is null || after is null || images is null || after.ActorId != request.ActorId)
                return Refuse(DocumentSaveIssue.Denied);
            if (!before.HasSameRevision(after) || !after.HasSameRevision(source.Properties) ||
                images.Images.SingleOrDefault(image => image.ImageId == source.Image.ImageId) != source.Image)
                return Refuse(DocumentSaveIssue.Conflict);
        }
        if (request.Intent.Mode == DocumentSaveMode.CopyImage && request.Source is not EditingDocumentSaveSource)
            return Refuse(DocumentSaveIssue.CapabilityUnavailable);
        // ADR0007: исходное обновление файла не принимает ожидаемую версию; клиентские чтения не обеспечивают CAS.
        // Собственное копирование — отдельная вставка нового представления, а не замена на месте или запрос репликации.
        if (request.Intent.Mode == DocumentSaveMode.ReplaceImage) return Refuse(DocumentSaveIssue.CapabilityUnavailable);
        if (request.Source.CapturedAcquisition() is { } acquisition)
        {
            // Тот же исходный запрос строки и значения по умолчанию, что при фиксации: связь может измениться при проверке или работе кодека.
            // Отдельное свежее чтение не является серверным захватом или CAS; завершение всё равно проверяет фактическую связь.
            var captured = acquisition.Capture.Facts;
            var current = await new SqlDocumentFaxSaveFactsReader(database).ReadAsync(captured.Origin,
                request.ActorId, captured.Fax, token).ConfigureAwait(false);
            if (current is null) return Refuse(DocumentSaveIssue.Denied);
            if (current.AssociatedImageId is not null || current != captured) return Refuse(DocumentSaveIssue.Conflict);
        }
        var archive = await ReadArchiveAsync(request.Intent.ArchiveId, request.ActorId, token).ConfigureAwait(false);
        if (archive is null) return Refuse(DocumentSaveIssue.Denied);
        if (!archive.LocalNetworkMatched) return Refuse(DocumentSaveIssue.CapabilityUnavailable);
        if (request.Intent.DocumentId is { } documentId)
        {
            var current = await properties.ReadAsync(request.DestinationOrigin!, documentId, token).ConfigureAwait(false);
            if (current is null || current.ActorId != request.ActorId || current.AllowedFields != DocumentPropertyFields.All)
                return Refuse(DocumentSaveIssue.Denied);
            if (!current.HasSameRevision(request.DestinationBaseline!)) return Refuse(DocumentSaveIssue.Conflict);
            if (request.Intent.Mode == DocumentSaveMode.PrintedForm)
            {
                // Исходный RPC может удалить прежние печатные изображения до неатомарного файлового этапа.
                // Замена существующей печатной формы требует собственного зафиксированного состава, а не полномочий нового изображения.
                var imageSet = await content.ReadAsync(request.DestinationOrigin!, documentId, token).ConfigureAwait(false);
                if (imageSet is null) return Refuse(DocumentSaveIssue.Denied);
                if (imageSet.Images.Any(image => image.PrintedFormId == request.Intent.PrintedFormId))
                    return Refuse(DocumentSaveIssue.CapabilityUnavailable);
            }
        }
        var facts = await creation.ReadAsync(request.ActorId, request.Intent.Properties, token).ConfigureAwait(false);
        if (facts is null) return Refuse(DocumentSaveIssue.Denied);
        var review = DocumentCreationRules.Review(request.Intent.Properties, facts, DateOnly.FromDateTime(DateTime.Now));
        if (!review.IsValid || review.Candidate.Values != request.Intent.Properties.Values)
            return Refuse(DocumentSaveIssue.ReviewRequired);
        return new(DocumentSaveIssue.None, true, false, review.Confirmations, DocumentSaveBackend.NativeArchive);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        string ownedBasename, CancellationToken token)
    {
        var parameters = SqlArchiveImageProcedure.Build(request, stage, ownedBasename);
        var admission = await CheckAsync(request, token).ConfigureAwait(false);
        if (admission.Check(request) != DocumentSaveIssue.None) return new(null, true);
        try
        {
            var result = await procedures.ExecuteProcedureAsync("Save.Native.Image", SqlArchiveImageProcedure.Name, parameters, token).ConfigureAwait(false);
            // Штатный RPC всё равно требует независимых текущих метаданных и физического подтверждения.
            return new(SqlArchiveImageProcedure.ObserveIdentities(result.Outputs), false);
        }
        catch (DatabaseNonQueryException failure)
        {
            if (SqlArchiveImageProcedure.ObserveIdentities(failure.Outputs) is { } identities)
                throw new DocumentSaveDispatchException(identities);
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        }
        catch (DatabaseNonQueryCanceledException failure)
        {
            if (SqlArchiveImageProcedure.ObserveIdentities(failure.Outputs) is { } identities)
                throw new DocumentSaveDispatchException(identities);
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        }
    }

    /// <inheritdoc />
    public async Task<NativeDocumentSaveMetadata?> ReadCommittedAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry); DocumentSaveJournalRules.Validate(entry);
        if (entry.Backend != DocumentSaveBackend.NativeArchive || entry.Identities is not { } ids || entry.Artifact is null || entry.StageToken is null)
            return null;
        var archive = await ReadArchiveAsync(entry.ArchiveId, entry.ActorId, token).ConfigureAwait(false);
        if (archive is null) return null;
        var scope = new DocumentNodeContext(ids.DocumentId);
        var before = await properties.ReadAsync(scope, ids.DocumentId, token).ConfigureAwait(false);
        if (before is null || before.ActorId != entry.ActorId || before.AllowedFields != DocumentPropertyFields.All) return null;
        var images = await content.ReadAsync(scope, ids.DocumentId, token).ConfigureAwait(false);
        var image = images?.Images.SingleOrDefault(value => value.ImageId == ids.ImageId);
        if (image is null || image.DocumentId != ids.DocumentId || image.Pages != entry.Artifact.Pages || image.Bytes != entry.Artifact.Bytes)
            return null;
        var copies = await ((IArchiveLocationProvider)content).ReadAsync(scope, ids.DocumentId, ids.ImageId, token).ConfigureAwait(false);
        if (copies is null || !copies.Any(copy => copy.ArchiveId == entry.ArchiveId)) return null;
        var after = await properties.ReadAsync(scope, ids.DocumentId, token).ConfigureAwait(false);
        if (after is null || !before.HasSameRevision(after)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        return new(archive, image, images!.MainImageId, after);
    }

    /// <summary>Небольшое доверенное представление каталога без свойств, содержимого документа и диагностики.</summary>
    private sealed record ArchiveRow(int ArchiveId, int ActorId, string Server, string LocalRoot, string NetworkRoot, bool LocalNetworkMatched);
}
