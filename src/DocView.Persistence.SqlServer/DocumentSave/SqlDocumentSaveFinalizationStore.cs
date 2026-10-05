using System.Collections.Immutable;
using System.Data;
using System.Text;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Source-compatible B13 persons, general-link and fax writes through their original SQL boundaries.</summary>
/// <remarks>Used by DocumentSaveFinalization only after independently confirmed native content. DataAccess owns all
/// connections/commands/readers and finite deadlines. Read-only full-revision preflights are not atomic server CAS;
/// no outer transaction, retry, client audit assignment, graph substitution or master/file action is introduced.
/// Normal write responses are followed by an independent ten-second authorized receipt read, retaining confirmed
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
        var values = new Dictionary<string, object?> { ["DocID"] = identities.DocumentId };
        var names = new string[selected.Length];
        for (int index = 0; index < selected.Length; index++)
        {
            names[index] = "@SavePerson" + index;
            values[names[index][1..]] = selected[index];
        }
        // Preserve the original ordered statements. Set-based INSERT changes trigger batching/effects;
        // Position and audit values must continue to come from existing defaults/triggers.
        var sql = new StringBuilder("DELETE FROM ЛицаДокументов WHERE КодДокумента=@DocID AND Положение=0 AND КодЛица NOT IN (")
            .AppendJoin(',', names).Append("""
            ) AND NOT EXISTS(SELECT * FROM ПодписиДокументов
              WHERE ПодписиДокументов.КодДокумента=ЛицаДокументов.КодДокумента
                AND ПодписиДокументов.Дата=ЛицаДокументов.Изменено);
            """);
        foreach (string name in names)
            sql.Append("IF NOT EXISTS(SELECT * FROM ЛицаДокументов(NOLOCK) WHERE КодДокумента=@DocID AND КодЛица=")
                .Append(name).Append(") INSERT INTO ЛицаДокументов(КодДокумента,КодЛица) VALUES(@DocID,")
                .Append(name).Append(");");
        sql.Append("SELECT 1 AS Responded;"); // Read-only normal completion observation, never a rollback guarantee.
        var rows = await database.ExecuteNonAtomicAsync<Receipt>("Save.Finalize.Persons", sql.ToString(), values, token).ConfigureAwait(false);
        RequireResponse(rows);
        using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var after = await ReadCurrentAsync(scope, identities.DocumentId, observation.Token).ConfigureAwait(false);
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
            // Preserve the original NOLOCK skip decision, but never turn a dirty observation into completion.
            return await HasLinkAsync(parentId, childId, token, confirmedRead: true).ConfigureAwait(false) ?
                new(DocumentSaveIssue.None, current) : new(DocumentSaveIssue.Conflict);
        }
        // The active save wrapper supplies exactly these three inputs, including explicit NULL for the field.
        // sp_MakeDocsLink owns graph checks, its transaction, rights/audit and post-commit autodate effects.
        await procedures.ExecuteProcedureAsync("Save.Finalize.Link", "sp_MakeDocsLink",
            [new("@ParentDocID", SqlDbType.Int, parentId), new("@ChildDocID", SqlDbType.Int, childId),
                new("@FildID", SqlDbType.Int, DBNull.Value)], token).ConfigureAwait(false);
        using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        if (!await HasLinkAsync(parentId, childId, observation.Token, confirmedRead: true).ConfigureAwait(false))
            return new(DocumentSaveIssue.InvalidReceipt);
        var after = await ReadCurrentAsync(scope, identities.DocumentId, observation.Token).ConfigureAwait(false);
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
            SELECT TOP(2) f.Direction,
              CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM vwИзображенияДокументов i
                WHERE i.КодИзображенияДокумента=@ImageID AND i.КодДокумента=@DocID) THEN 1 ELSE 0 END) AS HasImage
            FROM vwФаксы f WHERE f.КодФакса=@FaxID;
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
            INSERT INTO Факсы_ИзображенияДокументов(КодФакса,КодИзображенияДокумента) VALUES(@FaxID,@ImageID);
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

    /// <summary>Reads the bounded existing B11 canonical projection under the exact B13 destination or new pinned scope.</summary>
    private async Task<DocumentPropertySnapshot?> ReadCurrentAsync(DocumentReadContext scope, int documentId, CancellationToken token)
    {
        var values = SqlDocumentPropertyStore.Parameters(scope, documentId, out var prelude, out var filter);
        var rows = await database.QueryAsync<SqlDocumentPropertyStore.PropertyRow>("Save.Finalize.Current",
            DocumentPropertySql.Actor + prelude + "DECLARE @PropertyOutcome int=1;" + DocumentPropertySql.Snapshot(scope, filter),
            values, token).ConfigureAwait(false);
        return SqlDocumentPropertyStore.Snapshot(rows, documentId);
    }

    /// <summary>Original any-field direct-link check; no client graph traversal or hidden relation details leave the provider.</summary>
    private async Task<bool> HasLinkAsync(int parentId, int childId, CancellationToken token, bool confirmedRead = false)
    {
        var rows = await database.QueryAsync<int>("Save.Finalize.LinkExists", $"""
            SELECT TOP(1) КодСвязиДокументов FROM vwСвязиДокументов{(confirmedRead ? "" : "(NOLOCK)")}
              WHERE КодДокументаВытекающего=@КодДокументаВытекающего AND КодДокументаОснования=@КодДокументаОснования;
            """, new Dictionary<string, object?> { ["КодДокументаОснования"] = parentId, ["КодДокументаВытекающего"] = childId }, token).ConfigureAwait(false);
        if (rows.Count > 1 || rows.Any(id => id <= 0)) throw new InvalidDataException("Invalid direct-link observation.");
        return rows.Count == 1;
    }

    /// <summary>Reads at most two association identities solely to detect exact completion or a conflicting original fax choice.</summary>
    private async Task<IReadOnlyList<int>> ReadFaxImagesAsync(int faxId, CancellationToken token, bool confirmedRead = false)
    {
        var rows = await database.QueryAsync<int>("Save.Finalize.FaxImages", $"""
            SELECT TOP(2) КодИзображенияДокумента FROM Факсы_ИзображенияДокументов{(confirmedRead ? "" : "(NOLOCK)")} WHERE КодФакса=@ID;
            """, new { ID = faxId }, token).ConfigureAwait(false);
        if (rows.Count > 2 || rows.Any(id => id <= 0)) throw new InvalidDataException("Invalid fax association observation.");
        return rows;
    }

    /// <summary>New actual document identities obtain only their existing authorized pinned scope, never synthetic work membership.</summary>
    private static DocumentReadContext SavedScope(DocumentSaveRequest request, DocumentSaveIdentities identities) =>
        request.Intent.DocumentId is null ? new DocumentNodeContext(identities.DocumentId) : request.DestinationOrigin!;

    /// <summary>Checks the current exact revision without pretending that a separate read holds authority through the write.</summary>
    private static DocumentSaveIssue Check(DocumentPropertySnapshot? current, DocumentPropertySnapshot expected) =>
        current is null || current.ActorId != expected.ActorId || current.AllowedFields != DocumentPropertyFields.All ? DocumentSaveIssue.Denied :
        current.HasSameRevision(expected) ? DocumentSaveIssue.None : DocumentSaveIssue.Conflict;

    /// <summary>Person triggers may change person/audit/rights rows; document requisites themselves must remain unchanged.</summary>
    private static bool SameMetadata(DocumentPropertySnapshot before, DocumentPropertySnapshot after) =>
        before.DocumentId == after.DocumentId && before.ActorId == after.ActorId && before.Values == after.Values &&
        before.PersistedDate == after.PersistedDate && before.SavedBy == after.SavedBy && before.SavedAt == after.SavedAt &&
        before.ModifiedBy == after.ModifiedBy && before.ModifiedAt == after.ModifiedAt &&
        before.HasElectronicData == after.HasElectronicData && before.HasCustomName == after.HasCustomName && before.AutoNumberMode == after.AutoNumberMode;

    /// <summary>Rejects fabricated/mixed identities before any SQL; physical confirmation remains the server probe's responsibility.</summary>
    private static void Validate(DocumentSaveRequest request, DocumentSaveIdentities identities, DocumentPropertySnapshot expected)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(identities); identities.Validate();
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.DocumentId != identities.DocumentId || expected.ActorId != request.ActorId ||
            request.Intent.DocumentId is { } documentId && documentId != identities.DocumentId ||
            request.Intent.ImageId is { } imageId && imageId != identities.ImageId)
            throw new ArgumentException("Invalid native finalization identities.");
    }

    /// <summary>A normal batch response must be observed before any post-read can claim this step was dispatched successfully.</summary>
    private static void RequireResponse(IReadOnlyList<Receipt> rows)
    {
        if (rows.Count != 1 || rows[0].Responded != 1) throw new InvalidDataException("Unconfirmed original finalization response.");
    }

    /// <summary>Read-only normal completion sentinel appended after the original ordered writes.</summary>
    private sealed record Receipt(int Responded);
    /// <summary>Current authorized fax direction and exact visible saved-image identity; no fax bodies or contacts are transferred.</summary>
    private sealed record FaxFact(int Direction, bool HasImage);
}
