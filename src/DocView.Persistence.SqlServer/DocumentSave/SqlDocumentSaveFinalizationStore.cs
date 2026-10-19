using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Совместимые с источником записи лиц, общих связей и факса при сохранении через исходные границы SQL.</summary>
/// <remarks>Used by DocumentSaveFinalization only after independently confirmed native content. DataAccess owns all
/// connections/commands/readers and finite deadlines. Read-only full-revision preflights are not atomic server CAS;
/// no outer transaction, retry, client audit assignment, graph substitution or master/file action is introduced.
/// Non-fax normal write responses are followed by an independent authorized SQL receipt read under the central timeout, retaining confirmed
/// effects despite late caller cancellation. Errors leave earlier statements/steps potentially committed.</remarks>
public sealed class SqlDocumentSaveFinalizationStore(INonTransactionalDatabaseExecutor database,
    INonQueryDatabaseExecutor procedures) : IDocumentSaveFinalizationStore
{
    /// <inheritdoc />
    public async Task<DocumentSaveFinalizationStep> SetPersonsAsync(DocumentSaveRequest request,
        DocumentSaveIdentities identities, DocumentPropertySnapshot expected, CancellationToken token)
    {
        Validate(request, identities, expected);
        var scope = SavedScope(request, identities);
        var current = await ReadCurrentAsync(scope, identities.DocumentId, token).ConfigureAwait(false);
        var issue = Check(current, expected);
        if (issue != DocumentSaveIssue.None) return new(issue);
        ImmutableArray<int> selected = request.Intent.Properties.EditablePersonIds;
        if (request.Intent.Mode == DocumentSaveMode.ReplaceImage)
        {
            // Исходный SaveImgFile/DocImageFileUpdate не имеет продолжения SetDocPersons или аргументов метаданных.
            return request.Intent.Properties.Values == current!.Values &&
                selected.SequenceEqual(current.Persons.Where(person => person.Position == 0).Select(person => person.PersonId))
                ? new(DocumentSaveIssue.None, current) : new(DocumentSaveIssue.ReviewRequired);
        }
        // Полный AddDBDoc вызывает SetDocPersons только при положительном personCount; пустой выбор никогда не очищает роли.
        if (selected.IsEmpty) return new(DocumentSaveIssue.None, current);
        var command = DocumentPersonSql.Build(identities.DocumentId, selected);
        var rows = await database.ExecuteNonAtomicAsync<Receipt>("Save.Finalize.Persons", command.Sql, command.Values, token).ConfigureAwait(false);
        RequireResponse(rows);
        // Независимое подтверждение SQL использует срок ожидания исполнителя и переживает позднюю отмену вызывающего.
        var after = await ReadCurrentAsync(scope, identities.DocumentId, CancellationToken.None).ConfigureAwait(false);
        if (after is null || after.ActorId != request.ActorId || after.AllowedFields != DocumentPropertyFields.All ||
            !SameMetadata(current!, after) || !current!.Signatures.SequenceEqual(after.Signatures) ||
            selected.Any(id => !after.Persons.Any(person => person.PersonId == id)) ||
            after.Persons.Any(person => person.Position == 0 && !selected.Contains(person.PersonId) && !person.SignatureProtected))
            return new(DocumentSaveIssue.InvalidReceipt);
        return new(DocumentSaveIssue.None, after);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveFinalizationStep> EnsureLinkAsync(DocumentSaveRequest request,
        DocumentSaveIdentities identities, DocumentPropertySnapshot expected, DocumentSaveLink link, CancellationToken token)
    {
        Validate(request, identities, expected); ArgumentNullException.ThrowIfNull(link);
        if (!request.Links.Contains(link)) throw new ArgumentException("Uncaptured save link.", nameof(link));
        if (link.FieldId is not null) return new(DocumentSaveIssue.CapabilityUnavailable);
        var scope = SavedScope(request, identities);
        var current = await ReadCurrentAsync(scope, identities.DocumentId, token).ConfigureAwait(false);
        var issue = Check(current, expected);
        if (issue != DocumentSaveIssue.None) return new(issue);
        var target = await ReadCurrentAsync(link.Target.Origin, link.Target.DocumentId, token).ConfigureAwait(false);
        issue = Check(target, link.Baseline);
        if (issue != DocumentSaveIssue.None) return new(issue);
        int parentId = link.Direction == CatalogLinkDirection.Bases ? link.Target.DocumentId : identities.DocumentId;
        int childId = link.Direction == CatalogLinkDirection.Bases ? identities.DocumentId : link.Target.DocumentId;
        if (parentId == childId) return new(DocumentSaveIssue.ReviewRequired);
        if (await HasLinkAsync(parentId, childId, token).ConfigureAwait(false))
        {
            // Сохраняем исходное решение пропуска NOLOCK, но не превращаем чтение незафиксированных данных в завершение.
            return await HasLinkAsync(parentId, childId, token, confirmedRead: true).ConfigureAwait(false) ?
                new(DocumentSaveIssue.None, current) : new(DocumentSaveIssue.Conflict);
        }
        // Активная оболочка сохранения передаёт именно эти три значения, включая явный NULL поля.
        // sp_MakeDocsLink владеет проверками графа, своей транзакцией, правами, аудитом и автоматическим изменением даты после фиксации.
        await procedures.ExecuteProcedureAsync("Save.Finalize.Link", "sp_MakeDocsLink",
            [new("@ParentDocID", SqlDbType.Int, parentId), new("@ChildDocID", SqlDbType.Int, childId),
                new("@FildID", SqlDbType.Int, DBNull.Value)], token).ConfigureAwait(false);
        // Независимое подтверждение SQL использует срок ожидания исполнителя и переживает позднюю отмену вызывающего.
        if (!await HasLinkAsync(parentId, childId, CancellationToken.None, confirmedRead: true).ConfigureAwait(false))
            return new(DocumentSaveIssue.InvalidReceipt);
        var after = await ReadCurrentAsync(scope, identities.DocumentId, CancellationToken.None).ConfigureAwait(false);
        if (after is null || after.ActorId != request.ActorId || after.AllowedFields != DocumentPropertyFields.All)
            return new(DocumentSaveIssue.InvalidReceipt);
        return new(DocumentSaveIssue.None, after);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveFinalizationStep> AssociateFaxAsync(DocumentSaveRequest request,
        DocumentSaveIdentities identities, DocumentPropertySnapshot expected, CancellationToken token)
    {
        Validate(request, identities, expected);
        if (request.Fax is not { } fax) throw new ArgumentException("Fax completion requires a captured fax.", nameof(request));
        var scope = SavedScope(request, identities);
        var current = await ReadCurrentAsync(scope, identities.DocumentId, token).ConfigureAwait(false);
        var issue = Check(current, expected);
        if (issue != DocumentSaveIssue.None) return new(issue);
        var values = new { FaxID = fax.FaxId, ImageID = identities.ImageId, DocID = identities.DocumentId };
        var facts = await database.QueryAsync<FaxFact>("Save.Finalize.FaxScope", """
            SELECT TOP (2) f.Direction,
            CONVERT (bit, CASE WHEN EXISTS (
                    SELECT 1
                    FROM vwИзображенияДокументов i
                    WHERE i.КодИзображенияДокумента = @ImageID
                    AND i.КодДокумента = @DocID) THEN 1
                ELSE 0
                END) AS HasImage
            FROM vwФаксы f
            WHERE f.КодФакса = @FaxID;
            """, values, token).ConfigureAwait(false);
        if (facts.Count == 0) return new(DocumentSaveIssue.Denied);
        if (facts.Count != 1 || facts[0].Direction != (fax.Incoming ? 1 : 2) || !facts[0].HasImage)
            return new(DocumentSaveIssue.Conflict);
        var associated = await ReadFaxImagesAsync(fax.FaxId, token).ConfigureAwait(false);
        if (associated.Count == 1 && associated[0] == identities.ImageId)
        {
            var confirmed = await ReadFaxImagesAsync(fax.FaxId, token, confirmedRead: true).ConfigureAwait(false);
            return confirmed.Count == 1 && confirmed[0] == identities.ImageId ?
                new(DocumentSaveIssue.None, current) : new(DocumentSaveIssue.Conflict);
        }
        if (associated.Count != 0) return new(DocumentSaveIssue.Conflict);
        var rows = await database.ExecuteNonAtomicAsync<Receipt>("Save.Finalize.Fax", """
            INSERT INTO Факсы_ИзображенияДокументов (КодФакса, КодИзображенияДокумента) VALUES (@FaxID, @ImageID);
            SELECT 1 AS Responded;
            """, new { values.FaxID, values.ImageID }, token).ConfigureAwait(false);
        RequireResponse(rows);
        using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        associated = await ReadFaxImagesAsync(fax.FaxId, observation.Token, confirmedRead: true).ConfigureAwait(false);
        if (associated.Count != 1 || associated[0] != identities.ImageId) return new(DocumentSaveIssue.InvalidReceipt);
        var after = await ReadCurrentAsync(scope, identities.DocumentId, observation.Token).ConfigureAwait(false);
        return after is not null && after.ActorId == request.ActorId && after.AllowedFields == DocumentPropertyFields.All &&
            current!.HasSameRevision(after) ? new(DocumentSaveIssue.None, after) : new(DocumentSaveIssue.InvalidReceipt);
    }

    /// <summary>Читает существующее ограниченное достоверное представление под точным назначением сохранения либо новой закреплённой областью.</summary>
    private async Task<DocumentPropertySnapshot?> ReadCurrentAsync(DocumentReadContext scope, int documentId, CancellationToken token)
    {
        var values = SqlDocumentPropertyStore.Parameters(scope, documentId, out var prelude, out var filter);
        var rows = await database.QueryAsync<SqlDocumentPropertyStore.PropertyRow>("Save.Finalize.Current",
            DocumentPropertySql.Actor + prelude + """
                DECLARE @PropertyOutcome int = 1;
                """ + DocumentPropertySql.Snapshot(scope, filter),
            values, token).ConfigureAwait(false);
        return SqlDocumentPropertyStore.Snapshot(rows, documentId);
    }

    /// <summary>Исходная проверка прямой связи любого поля; клиентский обход графа и скрытые подробности связей не выходят из поставщика.</summary>
    private async Task<bool> HasLinkAsync(int parentId, int childId, CancellationToken token, bool confirmedRead = false)
    {
        var rows = await database.QueryAsync<int>("Save.Finalize.LinkExists", $$"""
            SELECT TOP (1) КодСвязиДокументов
            FROM vwСвязиДокументов{{(confirmedRead ? "" : "(NOLOCK)")}}
            WHERE КодДокументаВытекающего = @КодДокументаВытекающего
            AND КодДокументаОснования = @КодДокументаОснования;
            """, new Dictionary<string, object?> { ["КодДокументаОснования"] = parentId, ["КодДокументаВытекающего"] = childId }, token).ConfigureAwait(false);
        if (rows.Count > 1 || rows.Any(id => id <= 0)) throw new InvalidDataException("Invalid direct-link observation.");
        return rows.Count == 1;
    }

    /// <summary>Читает не более двух идентификаторов связи только для выявления точного завершения и конфликта исходного выбора факса.</summary>
    private async Task<IReadOnlyList<int>> ReadFaxImagesAsync(int faxId, CancellationToken token, bool confirmedRead = false)
    {
        var rows = await database.QueryAsync<int>("Save.Finalize.FaxImages", $$"""
            SELECT TOP (2) КодИзображенияДокумента
            FROM Факсы_ИзображенияДокументов{{(confirmedRead ? "" : "(NOLOCK)")}}
            WHERE КодФакса = @ID;
            """, new { ID = faxId }, token).ConfigureAwait(false);
        if (rows.Count > 2 || rows.Any(id => id <= 0)) throw new InvalidDataException("Invalid fax association observation.");
        return rows;
    }

    /// <summary>Новые фактические документы получают только существующую разрешённую закреплённую область, а не искусственную рабочую принадлежность.</summary>
    private static DocumentReadContext SavedScope(DocumentSaveRequest request, DocumentSaveIdentities identities) =>
        request.Intent.DocumentId is null ? new DocumentNodeContext(identities.DocumentId) : request.DestinationOrigin!;

    /// <summary>Проверяет точную текущую версию без утверждения, что отдельное чтение удерживает полномочия до записи.</summary>
    private static DocumentSaveIssue Check(DocumentPropertySnapshot? current, DocumentPropertySnapshot expected) =>
        current is null || current.ActorId != expected.ActorId || current.AllowedFields != DocumentPropertyFields.All ? DocumentSaveIssue.Denied :
        current.HasSameRevision(expected) ? DocumentSaveIssue.None : DocumentSaveIssue.Conflict;

    /// <summary>Триггеры лиц могут менять строки лиц, аудита и прав; сами реквизиты документа должны остаться неизменными.</summary>
    private static bool SameMetadata(DocumentPropertySnapshot before, DocumentPropertySnapshot after) =>
        before.DocumentId == after.DocumentId && before.ActorId == after.ActorId && before.Values == after.Values &&
        before.PersistedDate == after.PersistedDate && before.SavedBy == after.SavedBy && before.SavedAt == after.SavedAt &&
        before.ModifiedBy == after.ModifiedBy && before.ModifiedAt == after.ModifiedAt &&
        before.HasElectronicData == after.HasElectronicData && before.HasCustomName == after.HasCustomName && before.AutoNumberMode == after.AutoNumberMode;

    /// <summary>Отклоняет выдуманные и смешанные идентификаторы до SQL; физическое подтверждение остаётся ответственностью серверной проверки.</summary>
    private static void Validate(DocumentSaveRequest request, DocumentSaveIdentities identities, DocumentPropertySnapshot expected)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(identities); identities.Validate();
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.DocumentId != identities.DocumentId || expected.ActorId != request.ActorId ||
            request.Intent.DocumentId is { } documentId && documentId != identities.DocumentId ||
            request.Intent.ImageId is { } imageId && imageId != identities.ImageId)
            throw new ArgumentException("Invalid native finalization identities.");
    }

    /// <summary>Нормальный ответ набора должен наблюдаться до утверждения последующего чтения об успешной отправке шага.</summary>
    private static void RequireResponse(IReadOnlyList<Receipt> rows)
    {
        if (rows.Count != 1 || rows[0].Responded != 1) throw new InvalidDataException("Unconfirmed original finalization response.");
    }

    /// <summary>Признак нормального завершения только для чтения, добавляемый после исходных упорядоченных записей.</summary>
    private sealed record Receipt(int Responded);
    /// <summary>Текущие разрешённые направление факса и точный видимый идентификатор сохранённого изображения; тела факсов и контакты не передаются.</summary>
    private sealed record FaxFact(int Direction, bool HasImage);
}
