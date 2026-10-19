using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Реальные общие связи через исходные граф и процедуру и границы упорядочения и удаления с автоматической фиксацией.</summary>
/// <remarks>DataAccess owns connections, readers and finite deadlines. Source graph/cardinality/rights/audit/autodate
/// and accounting effects stay server-owned; no client graph walk, outer transaction, retry or field-link creation.
/// Full read-only endpoint/relation preflight is not atomic authorization. Normal RPC return parameters are read
/// after all result sets finish; hidden cycle payload is discarded. Uncertain writes never invent history receipts.</remarks>
public sealed class SqlDocumentLinkStore(INonTransactionalDatabaseExecutor database,
    INonQueryDatabaseExecutor procedures) : IDocumentLinkStore
{
    /// <inheritdoc />
    public async Task<DocumentLinkCheck> CheckAsync(DocumentLinkProposal proposal, CancellationToken token)
    {
        DocumentLinkRules.Validate(proposal);
        if (proposal.ParentId == proposal.ChildId) return DocumentLinkCheck.Self;
        if (proposal.FieldId is not null) return DocumentLinkCheck.Denied;
        var values = ProposalValues(proposal);
        var rows = await database.QueryAsync<int>("Links.Check.Scope", Header(proposal.Root, proposal.Target, values) +
            "SELECT 1 AS Authorized;", values, token).ConfigureAwait(false);
        if (rows.Count == 0) return DocumentLinkCheck.Denied;
        if (rows.Count != 1 || rows[0] != 1) throw new InvalidDataException("Invalid link authority observation.");
        return await OriginalCheckAsync(proposal, token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<DocumentLinkRelation?> ReadAsync(DocumentLinkScope scope, int linkId, CancellationToken token)
    {
        DocumentLinkRules.Validate(scope); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(linkId);
        var values = new Dictionary<string, object?> { ["LinkId"] = linkId };
        var rows = await database.QueryAsync<DocumentLinkRelation>("Links.Read", DocumentPropertySql.Actor +
            Context(scope, "Root", values, false) + $$"""
                SELECT {{DocumentLinkSql.Columns}}
                FROM dbo.vwСвязиДокументов link
                WHERE link.КодСвязиДокументов = @LinkId
                AND (link.КодДокументаОснования = @RootDocumentId
                    OR link.КодДокументаВытекающего = @RootDocumentId);
                """, values, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    }

    /// <inheritdoc />
    public async Task<DocumentLinkReceipt> AddAsync(DocumentLinkReview expected, CancellationToken token)
    {
        var proposal = expected.Proposal; DocumentLinkRules.Validate(proposal);
        if (expected.Check != DocumentLinkCheck.Available || proposal.ParentId == proposal.ChildId || proposal.FieldId is not null ||
            expected.Root.DocumentId != proposal.Root.DocumentId || expected.Target.DocumentId != proposal.Target.DocumentId ||
            expected.Root.AllowedFields != DocumentPropertyFields.All || expected.Target.AllowedFields != DocumentPropertyFields.All)
            return Empty(DocumentLinkOutcome.Denied);
        var values = ProposalValues(proposal);
        string preflight = Header(proposal.Root, proposal.Target, values) + Expected(expected.Root, "Root", values) +
            Expected(expected.Target, "Target", values) + "SELECT 0 AS Outcome;";
        var facts = await database.QueryAsync<int>("Links.Add.Preflight", preflight, values, token).ConfigureAwait(false);
        if (facts.Count == 0) return Empty(DocumentLinkOutcome.Denied);
        if (facts.Count != 1 || facts[0] is not (0 or 1)) throw new InvalidDataException("Invalid link preflight.");
        if (facts[0] == 1) return Empty(DocumentLinkOutcome.Conflict);
        var check = await OriginalCheckAsync(proposal, token).ConfigureAwait(false);
        if (check != DocumentLinkCheck.Available) return Empty(DocumentLinkOutcome.Obstructed, check);
        try
        {
            var result = await procedures.ExecuteProcedureAsync("Links.Add", "sp_MakeDocsLink",
                [new("@ParentDocID", SqlDbType.Int, proposal.ParentId), new("@ChildDocID", SqlDbType.Int, proposal.ChildId),
                    new("@FildID", SqlDbType.Int, DBNull.Value),
                    new("@ReturnValue", SqlDbType.Int, null, ParameterDirection.ReturnValue)], token).ConfigureAwait(false);
            int actualId = ReturnValue(result);
            if (actualId <= 0) throw new DocumentLinkException(result.OperationId.ToString("N"), true);
            // Независимое подтверждение SQL использует срок исполнителя и сохраняется при поздней отмене вызывающего.
            var afterValues = ProposalValues(proposal); afterValues["ActualId"] = actualId;
            var rows = await database.QueryAsync<DocumentLinkRelation>("Links.Add.Receipt",
                Header(proposal.Root, proposal.Target, afterValues) + $$"""
                    SELECT {{DocumentLinkSql.Columns}}
                    FROM dbo.vwСвязиДокументов link
                    WHERE link.КодСвязиДокументов = @ActualId
                    AND link.КодДокументаОснования = @ParentId
                    AND link.КодДокументаВытекающего = @ChildId
                    AND link.КодПоляДокумента IS NULL;
                    """, afterValues, CancellationToken.None).ConfigureAwait(false);
            if (rows.Count != 1 || rows[0].Id != actualId) throw new DocumentLinkException(result.OperationId.ToString("N"), true);
            return new(DocumentLinkOutcome.Committed, [new(null, rows[0])]);
        }
        catch (DocumentLinkException) { throw; }
        catch (DatabaseNonQueryException error) { throw new DocumentLinkException(error.Failure.OperationId.ToString("N"), error.Failure.CommitOutcomeUnknown); }
        catch (DatabaseNonQueryCanceledException error) { throw new DocumentLinkException(error.OperationId.ToString("N"), error.DispatchAttempted); }
        catch (Exception) { throw new DocumentLinkException(Guid.NewGuid().ToString("N"), true); }
    }

    /// <inheritdoc />
    public Task<DocumentLinkReceipt> DeleteAsync(DocumentLinkSnapshot expected, CancellationToken token)
    {
        if (!DocumentLinkRules.CanDelete(expected)) return Task.FromResult(Empty(DocumentLinkOutcome.Denied));
        var values = new Dictionary<string, object?>();
        string sql = Header(expected.Scope, expected.TargetScope, values) + Expected(expected.Root, "Root", values) + Expected(expected.Target, "Target", values);
        Bind(values, "First", expected.Relation);
        sql += DocumentLinkSql.Compare("First") + """
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwСвязиДокументовПорядок
                WHERE КодСвязиДокументов = @FirstId)
            BEGIN
                SELECT 2 AS Outcome;
                RETURN;
            END;
            DELETE dbo.vwСвязиДокументовПорядок
            WHERE КодСвязиДокументов = @FirstId;
            IF EXISTS (
                SELECT 1
                FROM dbo.СвязиДокументов
                WHERE КодСвязиДокументов = @FirstId)
            RAISERROR ('Selected link deletion is unconfirmed.', 16, 1);
            SELECT 0 AS Outcome;
            """;
        return WriteAsync("Links.Delete", sql, values, [expected.Relation], token);
    }

    /// <inheritdoc />
    public Task<DocumentLinkReceipt> SwapAsync(DocumentLinkSnapshot first, DocumentLinkSnapshot second, CancellationToken token)
    {
        if (!DocumentLinkRules.CanSwap(first, second)) return Task.FromResult(Empty(DocumentLinkOutcome.Denied));
        if (!first.Root.HasSameRevision(second.Root)) return Task.FromResult(Empty(DocumentLinkOutcome.Conflict));
        var values = new Dictionary<string, object?>();
        string sql = Header(first.Scope, first.TargetScope, values, second.TargetScope) + Expected(first.Root, "Root", values) +
            Expected(first.Target, "Target", values) + Expected(second.Target, "Other", values);
        Bind(values, "First", first.Relation); Bind(values, "Second", second.Relation);
        string order = first.Direction == CatalogLinkDirection.Bases ? "ПорядокОснования" : "ПорядокВытекающего";
        string firstOrder = first.Direction == CatalogLinkDirection.Bases ? "@FirstParentOrder" : "@FirstChildOrder";
        string secondOrder = first.Direction == CatalogLinkDirection.Bases ? "@SecondParentOrder" : "@SecondChildOrder";
        sql += DocumentLinkSql.Compare("First") + DocumentLinkSql.Compare("Second") + $$"""
            IF (
                SELECT COUNT (*)
                FROM dbo.vwСвязиДокументовПорядок
                WHERE КодСвязиДокументов IN (@FirstId, @SecondId)) <> 2
            BEGIN
                SELECT 2 AS Outcome;
                RETURN;
            END;
            IF {{firstOrder}} = {{secondOrder}}
            BEGIN
                SELECT 4 AS Outcome;
                RETURN;
            END;
            DECLARE @s1 int,
            @s2 int;
            SELECT @s1 = {{order}}
            FROM dbo.vwСвязиДокументовПорядок
            WHERE КодСвязиДокументов = @FirstId;
            SELECT @s2 = {{order}}
            FROM dbo.vwСвязиДокументовПорядок
            WHERE КодСвязиДокументов = @SecondId;
            UPDATE dbo.vwСвязиДокументовПорядок SET {{order}} = CASE WHEN КодСвязиДокументов = @FirstId THEN @s2
            ELSE @s1
            END
            WHERE КодСвязиДокументов IN (@FirstId, @SecondId);
            IF (
                SELECT COUNT (*)
                FROM dbo.СвязиДокументов
                WHERE КодСвязиДокументов IN (@FirstId, @SecondId)) <> 2
            OR EXISTS (
                SELECT 1
                FROM dbo.СвязиДокументов
                WHERE (КодСвязиДокументов = @FirstId
                    AND {{order}} <> @s2)
                OR (КодСвязиДокументов = @SecondId
                    AND {{order}} <> @s1))
            RAISERROR ('Selected link order exchange is unconfirmed.', 16, 1);
            SELECT 0 AS Outcome,
            {{DocumentLinkSql.Columns}}
            FROM dbo.СвязиДокументов link
            WHERE link.КодСвязиДокументов IN (@FirstId, @SecondId);
            """;
        return WriteAsync("Links.Swap", sql, values, [first.Relation, second.Relation], token);
    }

    /// <summary>Получает результат исходного RPC графа до чтения кода возврата; строки циклов не создаются.</summary>
    private async Task<DocumentLinkCheck> OriginalCheckAsync(DocumentLinkProposal proposal, CancellationToken token)
    {
        var result = await procedures.ExecuteProcedureAsync("Links.Check", "sp_CheckDocsLink",
            [new("@КодДокументаОснования", SqlDbType.Int, proposal.ParentId),
                new("@КодДокументаВытекающего", SqlDbType.Int, proposal.ChildId),
                new("@ReturnValue", SqlDbType.Int, null, ParameterDirection.ReturnValue)], token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return ReturnValue(result) switch
        {
            0 => DocumentLinkCheck.Available,
            1 => DocumentLinkCheck.Duplicate,
            2 => DocumentLinkCheck.Reverse,
            3 => DocumentLinkCheck.Cycle,
            _ => throw new InvalidDataException("Unrecognized original link check result.")
        };
    }

    /// <summary>Проверяет фактический результат Int32 без превращения NULL и неверных данных в разрешение или идентификатор.</summary>
    private static int ReturnValue(DatabaseNonQueryResult result)
    {
        if (result.Outputs.IsDefault || result.Outputs.Length != 1 || result.Outputs[0].Name != "@ReturnValue" || result.Outputs[0].Value is not int value)
            throw new InvalidDataException("Missing original link return observation.");
        return value;
    }

    /// <summary>Выполняет исходное независимое изменение представления и проверяет фактические квитанции без API транзакций.</summary>
    private async Task<DocumentLinkReceipt> WriteAsync(string operation, string sql, Dictionary<string, object?> values,
        ImmutableArray<DocumentLinkRelation> originals, CancellationToken token)
    {
        IReadOnlyList<ReceiptRow> rows;
        try { rows = await database.ExecuteNonAtomicAsync<ReceiptRow>(operation, sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentLinkException(error.OperationId.ToString("N"), error.CommitOutcomeUnknown); }
        if (rows.Count == 0) return Empty(DocumentLinkOutcome.Denied);
        var outcome = (DocumentLinkOutcome)rows[0].Outcome;
        if (!Enum.IsDefined(outcome) || rows.Count > 2 || rows.Any(row => row.Outcome != (int)outcome))
            throw new DocumentLinkException(Guid.NewGuid().ToString("N"), true);
        if (outcome != DocumentLinkOutcome.Committed) return Empty(outcome);
        if (operation == "Links.Delete") return new(outcome, [new(originals.Single(), null)]);
        if (rows.Count != originals.Length || rows.Any(row => !originals.Any(original => original.Id == row.Id)))
            throw new DocumentLinkException(Guid.NewGuid().ToString("N"), true);
        return new(outcome, rows.Select(row => new DocumentLinkChange(originals.Single(original => original.Id == row.Id), row.Relation())).ToImmutableArray());
    }

    private static DocumentLinkReceipt Empty(DocumentLinkOutcome outcome, DocumentLinkCheck check = DocumentLinkCheck.Available) => new(outcome, [], check);
    private static Dictionary<string, object?> ProposalValues(DocumentLinkProposal proposal) => new()
    { ["ParentId"] = proposal.ParentId, ["ChildId"] = proposal.ChildId };

    /// <summary>Проверка доступа зафиксированных конечных точек только чтением; не меняет изоляцию, не удерживает диапазонные блокировки и не обещает атомарность.</summary>
    private static string Header(DocumentLinkScope root, DocumentLinkScope target, Dictionary<string, object?> values, DocumentLinkScope? other = null) =>
        DocumentPropertySql.Actor + Context(root, "Root", values, true) + Context(target, "Target", values, true) +
        (other is null ? "" : Context(other, "Other", values, true));

    private static string Context(DocumentLinkScope scope, string prefix, Dictionary<string, object?> values, bool write)
    {
        DocumentLinkRules.Validate(scope);
        var origin = new Dictionary<string, object?>(); var access = DocumentReadSql.For(scope.Origin, origin);
        foreach (var parameter in origin) values.Add(prefix + parameter.Key, parameter.Value);
        values[prefix + "DocumentId"] = scope.DocumentId;
        return ScopedSql.Prefix(access.Prelude, prefix) + $$"""
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = @{{prefix}}DocumentId
                AND ({{ScopedSql.Prefix(access.Predicate, prefix)}}))
            RETURN;
            """ + (write ? $$"""
                IF ({{ScopedSql.Prefix(DocumentPropertySql.Allowed(scope.Origin), prefix)}}) <> 127
                RETURN;
                """ : "");
    }

    /// <summary>Полная предварительная проверка зафиксированных метаданных, лиц и подписей с отдельными пространствами параметров каждой конечной точки.</summary>
    private static string Expected(DocumentPropertySnapshot original, string prefix, Dictionary<string, object?> values)
    {
        var expected = new Dictionary<string, object?>(); SqlDocumentPropertyStore.AddExpected(expected, original);
        foreach (var parameter in expected) values.Add(prefix + parameter.Key, parameter.Value);
        return $$"""
            DECLARE @{{prefix}}PropertyActor int = @PropertyActor,
            @{{prefix}}PropertyOutcome int = 0;
            """ +
            ScopedSql.Prefix(DocumentPropertySql.Compare, prefix) + $$"""
                IF @{{prefix}}PropertyOutcome = 2
                BEGIN
                    SELECT 1 AS Outcome;
                    RETURN;
                END;
                """;
    }

    private static void Bind(Dictionary<string, object?> values, string prefix, DocumentLinkRelation row)
    {
        values[prefix + "Id"] = row.Id; values[prefix + "Parent"] = row.ParentId; values[prefix + "Child"] = row.ChildId;
        values[prefix + "Field"] = row.FieldId; values[prefix + "ParentOrder"] = row.ParentOrder; values[prefix + "ChildOrder"] = row.ChildOrder;
        values[prefix + "ModifiedBy"] = row.ModifiedBy; values[prefix + "ModifiedAt"] = row.ModifiedAt;
    }

    /// <summary>Фактическая квитанция упорядочения и удаления; ресурсы драйвера и исходные метаданные SQL не попадают в контракт приложения.</summary>
    private sealed class ReceiptRow
    {
        public int Outcome { get; set; }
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
