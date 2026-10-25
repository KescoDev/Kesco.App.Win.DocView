using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Executable original image RPC and authorized reads, with no client filesystem writes or simulator fallback.</summary>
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
        DocumentSaveExpectedMain? replacementMain = null;
        if (request.DestinationOrigin is SimulatorDocumentContext ||
            request.Source.CapturedEditingBaseline()?.Origin is SimulatorDocumentContext ||
            request.Source.CapturedAcquisition()?.Capture.Facts.Origin is SimulatorDocumentContext)
            return Refuse(DocumentSaveIssue.Denied);
        if (request.Source.CapturedEditingBaseline() is { } source)
        {
            // Prepared graph authority cannot outlive its original source/document revision.
            var before = await properties.ReadAsync(source.Origin, source.Image.DocumentId, token).ConfigureAwait(false);
            var images = await content.ReadAsync(source.Origin, source.Image.DocumentId, token).ConfigureAwait(false);
            var after = await properties.ReadAsync(source.Origin, source.Image.DocumentId, token).ConfigureAwait(false);
            if (before is null || after is null || images is null || after.ActorId != request.ActorId)
                return Refuse(DocumentSaveIssue.Denied);
            if (request.Intent.Mode == DocumentSaveMode.ReplaceImage &&
                (before.AllowedFields != DocumentPropertyFields.All || after.AllowedFields != DocumentPropertyFields.All ||
                    SignedImage(before, source.Image) || SignedImage(after, source.Image))) return Refuse(DocumentSaveIssue.Denied);
            if (!before.HasSameRevision(after) || !after.HasSameRevision(source.Properties) ||
                images.Images.SingleOrDefault(image => image.ImageId == source.Image.ImageId) != source.Image)
                return Refuse(DocumentSaveIssue.Conflict);
            if (request.Source is PreparedRemainderDocumentSaveSource remainder &&
                remainder.NativeParameters!.IsMain != (images.MainImageId == source.Image.ImageId))
                return Refuse(DocumentSaveIssue.Conflict);
            if (request.Intent.Mode == DocumentSaveMode.ReplaceImage) replacementMain = new(images.MainImageId);
        }
        if (request.Intent.Mode == DocumentSaveMode.CopyImage && request.Source is not EditingDocumentSaveSource)
            return Refuse(DocumentSaveIssue.CapabilityUnavailable);
        // ADR0007: original file-update has no expected revision argument; client reads do not establish CAS.
        // Native copy is a distinct new-rendition insert, never an in-place replacement or replication request.
        if (request.Intent.Mode == DocumentSaveMode.ReplaceImage && request.Source.CapturedEditingBaseline() is not
            { Properties.AllowedFields: DocumentPropertyFields.All }) return Refuse(DocumentSaveIssue.Denied);
        if (request.Intent.Mode == DocumentSaveMode.ReplaceImage &&
            (request.Intent.MakeMain || request.Intent.PrintedFormId is not null || request.Intent.OriginalStorageId is not null))
            return Refuse(DocumentSaveIssue.CapabilityUnavailable);
        if (request.Source.CapturedAcquisition() is { } acquisition)
        {
            // Same original row/default query as capture: association can change during the review or codec work.
            // A separate fresh read is not a server claim/CAS; finalization still checks the actual association.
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
                // The original RPC can delete previous printed images before the non-atomic file phase.
                // Existing printed replacement needs its own captured inventory, not new-image authority.
                var imageSet = await content.ReadAsync(request.DestinationOrigin!, documentId, token).ConfigureAwait(false);
                if (imageSet is null) return Refuse(DocumentSaveIssue.Denied);
                var matches = imageSet.Images.Where(image => image.PrintedFormId == request.Intent.PrintedFormId).OrderBy(image => image.ImageId).ToArray();
                var afterInventory = await properties.ReadAsync(request.DestinationOrigin!, documentId, token).ConfigureAwait(false);
                if (matches.Any(image => SignedImage(current, image) || afterInventory is not null && SignedImage(afterInventory, image)))
                    return Refuse(DocumentSaveIssue.Denied);
                if (afterInventory is null || !current.HasSameRevision(afterInventory)) return Refuse(DocumentSaveIssue.Conflict);
                if (request.PrintedReplacementInventory is { } captured)
                {
                    if (captured.MainImageId != imageSet.MainImageId || !matches.SequenceEqual(captured.Images.OrderBy(image => image.ImageId)))
                        return Refuse(DocumentSaveIssue.Conflict);
                }
                else if (matches.Length != 0) return Refuse(DocumentSaveIssue.ReviewRequired);
            }
        }
        var facts = await creation.ReadAsync(request.ActorId, request.Intent.Properties, token).ConfigureAwait(false);
        if (facts is null) return Refuse(DocumentSaveIssue.Denied);
        var review = DocumentCreationRules.Review(request.Intent.Properties, facts, DateOnly.FromDateTime(DateTime.Now));
        if (!review.IsValid || review.Candidate.Values != request.Intent.Properties.Values)
            return Refuse(DocumentSaveIssue.ReviewRequired);
        return new(DocumentSaveIssue.None, true, false, review.Confirmations, DocumentSaveBackend.NativeArchive)
        { LegacyNonAtomicReplacementAvailable = request.Intent.Mode == DocumentSaveMode.ReplaceImage || request.PrintedReplacementInventory is not null,
            ReplacementMain = replacementMain };
    }

    /// <inheritdoc />
    public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        string ownedBasename, CancellationToken token) => DispatchCoreAsync(request, stage, ownedBasename, null, token);

    /// <inheritdoc />
    public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        string ownedBasename, DocumentSaveJournalEntry expected, CancellationToken token)
    {
        DocumentSaveJournalRules.RequireNativeDispatch(request, stage, expected);
        return DispatchCoreAsync(request, stage, ownedBasename, expected, token);
    }

    private async Task<DocumentSaveDispatchResult> DispatchCoreAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        string ownedBasename, DocumentSaveJournalEntry? expected, CancellationToken token)
    {
        request.Validate();
        if (stage.ArchiveId != request.Intent.ArchiveId || stage.Artifact.Format != request.Selection.Format)
            throw new ArgumentException("Stage differs from captured native request.");
        var parameters = request.Source is PreparedRemainderDocumentSaveSource { NativeParameters: { } remainder }
            ? SqlArchiveImageProcedure.BuildRemainder(request.Intent.DocumentId!.Value, request.Intent.ImageId!.Value,
                remainder.IsMain, remainder.CapturedLocalDate, stage, ownedBasename)
            : SqlArchiveImageProcedure.Build(request, stage, ownedBasename);
        var admission = await CheckAsync(request, token).ConfigureAwait(false);
        if (admission.Check(request) != DocumentSaveIssue.None) return new(null, true);
        if (expected is not null && admission.ReplacementMain != expected.ReplacementMain) return new(null, true);
        try
        {
            var result = await procedures.ExecuteProcedureAsync("Save.Native.Image", SqlArchiveImageProcedure.Name, parameters, token).ConfigureAwait(false);
            // A normal RPC still requires independent current metadata and physical confirmation.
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
        if (!entry.ReplacedPrintedImageIds.IsEmpty && (images!.Images.Any(value => entry.ReplacedPrintedImageIds.Contains(value.ImageId)) ||
            images.Images.Count(value => value.PrintedFormId == entry.ExpectedImage.PrintedFormId) != 1 ||
            image.PrintedFormId != entry.ExpectedImage.PrintedFormId)) return null;
        var copies = await ((IArchiveLocationProvider)content).ReadAsync(scope, ids.DocumentId, ids.ImageId, token).ConfigureAwait(false);
        if (copies is null || !copies.Any(copy => copy.ArchiveId == entry.ArchiveId)) return null;
        var after = await properties.ReadAsync(scope, ids.DocumentId, token).ConfigureAwait(false);
        if (after is null || !before.HasSameRevision(after)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        return new(archive, image, images!.MainImageId, after);
    }

    /// <summary>Small trusted catalog projection; no properties, document content or diagnostics.</summary>
    private sealed record ArchiveRow(int ArchiveId, int ActorId, string Server, string LocalRoot, string NetworkRoot, bool LocalNetworkMatched);
    private static bool SignedImage(DocumentPropertySnapshot properties, DocumentImageMetadata image) =>
        properties.Signatures.Any(signature => signature.ImageId == image.ImageId ||
            signature.ImageId is null && signature.SignedAt > image.ModifiedAt);
}
