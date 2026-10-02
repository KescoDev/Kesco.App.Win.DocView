using System.Globalization;
using System.Text;
using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Authorized legacy-table folder-rule adapter; connections, transactions and sanitized failures belong to DataAccess.</summary>
/// <remarks>Uses original folder/rule views and audit triggers, no DDL. Writes lock authorization, destination and
/// rule ranges, compare complete captured revisions, validate lossless varchar storage, then reread post-trigger
/// receipts. Manual application shares the captured owner, not all employees visible through substitutions.
/// Existing server message-delivery procedures continue reading these records unchanged. SQL2008R2 syntax;
/// that server's runtime and production automatic delivery remain separate validation.</remarks>
public sealed partial class SqlFolderRuleStore(ITransactionalDatabaseExecutor database) :
    IFolderRuleReader, IFolderRuleWriter, IFolderRuleApplication
{
    /// <inheritdoc />
    public async Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token)
    {
        var values = Parameters(destination);
        values["Offset"] = page.Offset; values["EndRow"] = page.Offset + page.Size + 1;
        var rows = await ExecuteAsync(false, "Read", FolderRuleSql.Read, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        var rules = rows.Where(x => x.Id.HasValue).Select(x => Snapshot(x, destination)).ToArray();
        return new(Array.AsReadOnly(rules.Take(page.Size).ToArray()), rules.Length > page.Size);
    }

    /// <inheritdoc />
    public async Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey destination, FolderRuleDefinition definition,
        FolderRuleSnapshot? original, CancellationToken token)
    {
        var values = Parameters(destination, original is null ? [] : [original]);
        values["Id"] = original?.Id;
        AddDefinition(values, definition);
        var rows = await ExecuteAsync(true, "Save", FolderRuleSql.Save, values, token).ConfigureAwait(false);
        var row = rows.SingleOrDefault();
        return row is null ? new(FolderRuleOutcome.Unavailable) : new(row.Outcome,
            row.Id is null ? null : Snapshot(row, destination));
    }

    /// <inheritdoc />
    public async Task<FolderRuleDeleteResult> DeleteRulesAsync(IReadOnlyList<FolderRuleSnapshot> originals, CancellationToken token)
    {
        var rows = await ExecuteAsync(true, "Delete", FolderRuleSql.Delete,
            Parameters(originals[0].Destination, originals), token).ConfigureAwait(false);
        var row = rows.SingleOrDefault();
        return row is null ? new(FolderRuleOutcome.Unavailable) : new(row.Outcome, row.Deleted);
    }

    /// <summary>Fixed field/value mapping; user input is always a database parameter or XML text, never an identifier.</summary>
    private static void AddDefinition(Dictionary<string, object?> values, FolderRuleDefinition d)
    {
        values["Name"] = d.Name; values["Mode"] = (byte)d.Mode; values["TypeExpansion"] = (byte)d.TypeExpansion;
        values["SenderId"] = d.SenderId; values["RecipientId"] = d.RecipientId; values["SignerId"] = d.SignerId;
        values["TypeId"] = d.TypeId; values["PersonId"] = d.PersonId; values["RelatedDocumentId"] = d.RelatedDocumentId;
        values["MessageText"] = d.MessageText; values["NotSignerId"] = d.NotSignerId;
        values["NotPersonId"] = d.NotPersonId; values["UnrelatedDocumentId"] = d.UnrelatedDocumentId;
    }

    /// <summary>Serializes complete immutable originals for same-transaction comparison, not a schema change or stored XML rule.</summary>
    private static Dictionary<string, object?> Parameters(WorkFolderKey destination, IReadOnlyList<FolderRuleSnapshot>? originals = null)
    {
        var result = new Dictionary<string, object?> { ["EmployeeId"] = destination.EmployeeId, ["FolderId"] = destination.FolderId };
        var xml = new XElement("rules");
        foreach (var rule in originals ?? [])
        {
            var fields = new Dictionary<string, object?>(); AddDefinition(fields, rule.Definition);
            fields["Id"] = rule.Id; fields["ModifiedBy"] = rule.ModifiedBy;
            fields["ModifiedUtc"] = rule.ModifiedUtc.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture);
            // XML normalizes literal CR/LF. Encode only original text as UTF-16 bytes so CAS observes
            // the exact stored revision; this is a private parameter contract, not persisted rule XML.
            xml.Add(new XElement("rule", fields.Where(x => x.Value is not null).Select(x => new XElement(x.Key,
                x.Key is "Name" or "MessageText" ? Convert.ToBase64String(Encoding.Unicode.GetBytes((string)x.Value!)) : x.Value))));
        }
        result["Originals"] = xml.ToString(SaveOptions.DisableFormatting); return result;
    }

    private static FolderRuleSnapshot Snapshot(Row r, WorkFolderKey destination) => new(r.Id!.Value, destination,
        new(r.Name!, (FolderRuleMode)r.Mode, r.SenderId, r.RecipientId, r.SignerId, r.TypeId,
            (FolderRuleTypeExpansion)r.TypeExpansion, r.PersonId, r.RelatedDocumentId, r.MessageText,
            r.NotSignerId, r.NotPersonId, r.UnrelatedDocumentId), r.ModifiedBy, r.ModifiedUtc);

    /// <summary>Owns no connection or retry; converts sanitized database failures to the Application contract.</summary>
    private async Task<IReadOnlyList<Row>> ExecuteAsync(bool write, string action, string sql, object values, CancellationToken token)
    {
        try
        {
            return write ? await database.WriteAsync<Row>("FolderRule." + action, sql, values, token).ConfigureAwait(false)
                : await database.QueryAsync<Row>("FolderRule." + action, sql, values, token).ConfigureAwait(false);
        }
        catch (DatabaseFailureException error) { throw new FolderRuleException(error.OperationId.ToString("N")); }
    }

    private sealed class Row
    {
        public FolderRuleOutcome Outcome { get; set; }
        public int? Id { get; set; }
        public string? Name { get; set; }
        public byte Mode { get; set; }
        public byte TypeExpansion { get; set; }
        public int? SenderId { get; set; }
        public int? RecipientId { get; set; }
        public int? SignerId { get; set; }
        public int? TypeId { get; set; }
        public int? PersonId { get; set; }
        public int? RelatedDocumentId { get; set; }
        public string? MessageText { get; set; }
        public int? NotSignerId { get; set; }
        public int? NotPersonId { get; set; }
        public int? UnrelatedDocumentId { get; set; }
        public int ModifiedBy { get; set; }
        public DateTime ModifiedUtc { get; set; }
        public int Deleted { get; set; }
        public int Matched { get; set; }
        public int Added { get; set; }
        public int Removed { get; set; }
        public int? DocumentId { get; set; }
        public int? ChangedFolderId { get; set; }
        public bool? Present { get; set; }
    }
}
