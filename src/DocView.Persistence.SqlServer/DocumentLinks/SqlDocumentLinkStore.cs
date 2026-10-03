using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 B11 link mutations through original procedure/views, with conditional exact-origin guards.</summary>
/// <remarks>DataAccess alone owns connections/transactions. Source cardinality, propagation, audit, autodate and accounting
/// triggers remain authoritative. Bounded graph locks compensate for source NOLOCK; errors/uncertain receipts never retry.
/// No DDL or raw delete bypass. Runtime acceptance and production SQL2008R2 validation belong to the B11 testing phase.</remarks>
public sealed class SqlDocumentLinkStore(ITransactionalDatabaseExecutor database) : IDocumentLinkStore
{
    /// <inheritdoc />
    public async Task<DocumentLinkCheck> CheckAsync(DocumentLinkProposal proposal, CancellationToken token)
    {
        DocumentLinkRules.Validate(proposal);
        var values = ProposalValues(proposal);
        string sql = DocumentPropertySql.Actor + Context(proposal.Root, "Root", values, true) + Context(proposal.Target, "Target", values, true) +
            DocumentLinkSql.Graph(false) + "SELECT @LinkCheck AS Result;";
        var rows = await database.QueryAsync<int>("Links.Check", sql, values, token).ConfigureAwait(false);
        return rows.Count == 0 ? DocumentLinkCheck.Denied : rows.Count == 1 && Enum.IsDefined(typeof(DocumentLinkCheck), rows[0]) ?
            (DocumentLinkCheck)rows[0] : throw new InvalidDataException("Invalid graph check projection.");
    }

    /// <inheritdoc />
    public async Task<DocumentLinkRelation?> ReadAsync(DocumentLinkScope scope, int linkId, CancellationToken token)
    {
        DocumentLinkRules.Validate(scope); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(linkId);
        var values = new Dictionary<string, object?> { ["LinkId"] = linkId };
        string sql = DocumentPropertySql.Actor + Context(scope, "Root", values, false) + $"""
            SELECT {DocumentLinkSql.Columns} FROM dbo.vwСвязиДокументов link WHERE link.КодСвязиДокументов=@LinkId
              AND (link.КодДокументаОснования=@RootDocumentId OR link.КодДокументаВытекающего=@RootDocumentId);
            """;
        var rows = await database.QueryAsync<DocumentLinkRelation>("Links.Read", sql, values, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    }

    /// <inheritdoc />
    public Task<DocumentLinkReceipt> AddAsync(DocumentLinkReview expected, CancellationToken token)
    {
        var proposal = expected.Proposal; DocumentLinkRules.Validate(proposal);
        if (expected.Check != DocumentLinkCheck.Available || proposal.ParentId == proposal.ChildId ||
            expected.Root.DocumentId != proposal.Root.DocumentId || expected.Target.DocumentId != proposal.Target.DocumentId ||
            expected.Root.AllowedFields != DocumentPropertyFields.All || expected.Target.AllowedFields != DocumentPropertyFields.All)
            return Task.FromResult(Empty(DocumentLinkOutcome.Denied));
        var values = ProposalValues(proposal);
        string sql = Header(proposal.Root, proposal.Target, values) + Expected(expected.Root, "Root", values) + Expected(expected.Target, "Target", values) +
            DocumentLinkSql.Graph(true) + """
            IF @LinkCheck<>0 BEGIN SELECT 3 AS Outcome,@LinkCheck AS CheckResult; RETURN; END;
            """ + DocumentLinkSql.ClosureLocks + $"""
            DECLARE @Before table {DocumentLinkSql.Table};
            INSERT @Before SELECT {DocumentLinkSql.RawColumns} FROM dbo.СвязиДокументов
              WHERE КодДокументаОснования=@ParentId AND КодДокументаВытекающего=@ChildId AND КодПоляДокумента IS NULL;
            DECLARE @NewId int;
            EXEC @NewId=dbo.sp_MakeDocsLink @ParentDocID=@ParentId,@ChildDocID=@ChildId,@FildID=@FieldId;
            IF @NewId IS NULL OR @NewId<=0 OR NOT EXISTS(SELECT 1 FROM dbo.СвязиДокументов WHERE КодСвязиДокументов=@NewId
              AND КодДокументаОснования=@ParentId AND КодДокументаВытекающего=@ChildId)
              RAISERROR('Link operation returned no persisted relation.',16,1);
            SELECT 0 AS Outcome,0 AS CheckResult,0 AS BeforeFlag,{DocumentLinkSql.Columns}
              FROM dbo.СвязиДокументов link WHERE link.КодСвязиДокументов=@NewId
            UNION ALL SELECT 0,0,1,Id,ParentId,ChildId,FieldId,ParentOrder,ChildOrder,ModifiedBy,ModifiedAt FROM @Before beforeLink
              WHERE NOT EXISTS(SELECT 1 FROM dbo.СвязиДокументов actual WHERE actual.КодСвязиДокументов=beforeLink.Id);
            """;
        return Write("Links.Add", sql, values, [], token);
    }

    /// <inheritdoc />
    public Task<DocumentLinkReceipt> DeleteAsync(DocumentLinkSnapshot expected, CancellationToken token)
    {
        if (!DocumentLinkRules.CanDelete(expected)) return Task.FromResult(Empty(DocumentLinkOutcome.Denied));
        var values = new Dictionary<string, object?>();
        string sql = Header(expected.Scope, expected.TargetScope, values) + Expected(expected.Root, "Root", values) + Expected(expected.Target, "Target", values);
        Bind(values, "First", expected.Relation);
        sql += DocumentLinkSql.Compare("First") + """
            IF NOT EXISTS(SELECT 1 FROM dbo.vwСвязиДокументовПорядок WHERE КодСвязиДокументов=@FirstId)
              BEGIN SELECT 2 AS Outcome; RETURN; END;
            DELETE dbo.vwСвязиДокументовПорядок WHERE КодСвязиДокументов=@FirstId;
            IF EXISTS(SELECT 1 FROM dbo.СвязиДокументов WHERE КодСвязиДокументов=@FirstId)
              RAISERROR('Link deletion did not remove the selected relation.',16,1);
            SELECT 0 AS Outcome;
            """;
        return Write("Links.Delete", sql, values, [expected.Relation], token);
    }

    /// <inheritdoc />
    public Task<DocumentLinkReceipt> SwapAsync(DocumentLinkSnapshot first, DocumentLinkSnapshot second, CancellationToken token)
    {
        if (!DocumentLinkRules.CanSwap(first, second)) return Task.FromResult(Empty(DocumentLinkOutcome.Denied));
        var values = new Dictionary<string, object?>();
        string sql = Header(first.Scope, first.TargetScope, values, second.TargetScope) +
            Expected(first.Root, "Root", values) + Expected(first.Target, "Target", values) + Expected(second.Target, "Other", values);
        // Both selected snapshots must describe the same captured root revision; otherwise no exchange can be confirmed.
        if (!first.Root.HasSameRevision(second.Root)) return Task.FromResult(Empty(DocumentLinkOutcome.Conflict));
        Bind(values, "First", first.Relation); Bind(values, "Second", second.Relation);
        string order = first.Direction == CatalogLinkDirection.Bases ? "ПорядокОснования" : "ПорядокВытекающего";
        string firstOrder = first.Direction == CatalogLinkDirection.Bases ? "@FirstParentOrder" : "@FirstChildOrder";
        string secondOrder = first.Direction == CatalogLinkDirection.Bases ? "@SecondParentOrder" : "@SecondChildOrder";
        sql += DocumentLinkSql.Compare("First") + DocumentLinkSql.Compare("Second") + $"""
            IF (SELECT COUNT(*) FROM dbo.vwСвязиДокументовПорядок WHERE КодСвязиДокументов IN(@FirstId,@SecondId))<>2
              BEGIN SELECT 2 AS Outcome; RETURN; END;
            IF {firstOrder}={secondOrder} BEGIN SELECT 4 AS Outcome; RETURN; END;
            UPDATE dbo.vwСвязиДокументовПорядок SET {order}=CASE WHEN КодСвязиДокументов=@FirstId THEN {secondOrder} ELSE {firstOrder} END
              WHERE КодСвязиДокументов IN(@FirstId,@SecondId);
            IF (SELECT COUNT(*) FROM dbo.СвязиДокументов WHERE КодСвязиДокументов IN(@FirstId,@SecondId))<>2
              RAISERROR('Link order update lost a selected relation.',16,1);
            SELECT 0 AS Outcome,0 AS CheckResult,0 AS BeforeFlag,{DocumentLinkSql.Columns}
              FROM dbo.СвязиДокументов link WHERE link.КодСвязиДокументов IN(@FirstId,@SecondId);
            """;
        return Write("Links.Swap", sql, values, [first.Relation, second.Relation], token);
    }

    /// <summary>Materializes bounded actual receipts before returning a confirmed commit; malformed receipts cannot become success.</summary>
    private async Task<DocumentLinkReceipt> Write(string operation, string sql, Dictionary<string, object?> values,
        ImmutableArray<DocumentLinkRelation> originals, CancellationToken token)
    {
        IReadOnlyList<ReceiptRow> rows;
        try { rows = await database.WriteAsync<ReceiptRow>(operation, sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentLinkException(error.OperationId.ToString(), error.CommitOutcomeUnknown); }
        if (rows.Count == 0) return Empty(DocumentLinkOutcome.Denied);
        var outcome = (DocumentLinkOutcome)rows[0].Outcome; var check = (DocumentLinkCheck)rows[0].CheckResult;
        if (!Enum.IsDefined(outcome) || !Enum.IsDefined(check) || rows.Count > 3 || rows.Any(x => x.Outcome != (int)outcome || x.CheckResult != (int)check))
            throw new InvalidDataException("Invalid relation receipt projection.");
        if (outcome != DocumentLinkOutcome.Committed) return Empty(outcome, check);
        if (operation == "Links.Delete") return new(outcome, [new(originals.Single(), null)]);
        var changes = rows.Select(row => row.BeforeFlag == 1 ? new DocumentLinkChange(row.Relation(), null) :
            new DocumentLinkChange(originals.FirstOrDefault(x => x.Id == row.Id), row.Relation())).ToImmutableArray();
        return new(outcome, changes, check);
    }

    private static DocumentLinkReceipt Empty(DocumentLinkOutcome outcome, DocumentLinkCheck check = DocumentLinkCheck.Available) => new(outcome, [], check);

    private static Dictionary<string, object?> ProposalValues(DocumentLinkProposal proposal) => new()
    { ["ParentId"] = proposal.ParentId, ["ChildId"] = proposal.ChildId, ["FieldId"] = proposal.FieldId };

    /// <summary>Locks known endpoints first; predicates retain separate variables/parameters even for two different saved searches.</summary>
    private static string Header(DocumentLinkScope root, DocumentLinkScope target, Dictionary<string, object?> values, DocumentLinkScope? other = null)
    {
        values["RootDocumentId"] = root.DocumentId; values["TargetDocumentId"] = target.DocumentId; values["OtherDocumentId"] = other?.DocumentId;
        return "SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;" + DocumentPropertySql.Actor + DocumentLinkSql.Locks +
            (root.Origin is SharedDocumentContext || target.Origin is SharedDocumentContext || other?.Origin is SharedDocumentContext ? DocumentLinkSql.SharedAuthorityLocks : "") +
            Context(root, "Root", values, true) + Context(target, "Target", values, true) + (other is null ? "" : Context(other, "Other", values, true));
    }

    private static string Context(DocumentLinkScope scope, string prefix, Dictionary<string, object?> values, bool write)
    {
        DocumentLinkRules.Validate(scope);
        var origin = new Dictionary<string, object?>(); var access = DocumentReadSql.For(scope.Origin, origin);
        foreach (var parameter in origin) values.Add(prefix + parameter.Key, parameter.Value);
        values[prefix + "DocumentId"] = scope.DocumentId;
        return ScopedSql.Prefix(access.Prelude, prefix) + $"""
            IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@{prefix}DocumentId AND ({ScopedSql.Prefix(access.Predicate, prefix)})) RETURN;
            """ + (write ? $"IF ({ScopedSql.Prefix(DocumentPropertySql.Allowed(scope.Origin), prefix)})<>127 RETURN;" : "");
    }

    /// <summary>Reuses full metadata/person/signature CAS with independent variables for each confirmed endpoint.</summary>
    private static string Expected(DocumentPropertySnapshot original, string prefix, Dictionary<string, object?> values)
    {
        var expected = new Dictionary<string, object?>(); SqlDocumentPropertyStore.AddExpected(expected, original);
        foreach (var parameter in expected) values.Add(prefix + parameter.Key, parameter.Value);
        return $"DECLARE @{prefix}PropertyActor int=@PropertyActor,@{prefix}PropertyOutcome int=0;" +
            ScopedSql.Prefix(DocumentPropertySql.Compare, prefix) + $"IF @{prefix}PropertyOutcome=2 BEGIN SELECT 1 AS Outcome; RETURN; END;";
    }

    private static void Bind(Dictionary<string, object?> values, string prefix, DocumentLinkRelation row)
    {
        values[prefix + "Id"] = row.Id; values[prefix + "Parent"] = row.ParentId; values[prefix + "Child"] = row.ChildId;
        values[prefix + "Field"] = row.FieldId; values[prefix + "ParentOrder"] = row.ParentOrder; values[prefix + "ChildOrder"] = row.ChildOrder;
        values[prefix + "ModifiedBy"] = row.ModifiedBy; values[prefix + "ModifiedAt"] = row.ModifiedAt;
    }

    /// <summary>One bounded adapter-only projection; metadata is used for receipts and never logged as document contents.</summary>
    private sealed class ReceiptRow
    {
        public int Outcome { get; set; }
        public int CheckResult { get; set; }
        public int BeforeFlag { get; set; }
        public int Id { get; set; }
        public int ParentId { get; set; }
        public int ChildId { get; set; }
        public int? FieldId { get; set; }
        public int ParentOrder { get; set; }
        public int ChildOrder { get; set; }
        public int ModifiedBy { get; set; }
        public DateTime ModifiedAt { get; set; }
        internal DocumentLinkRelation Relation() => new(Id, ParentId, ChildId, FieldId, ParentOrder, ChildOrder, ModifiedBy, ModifiedAt);
    }
}
