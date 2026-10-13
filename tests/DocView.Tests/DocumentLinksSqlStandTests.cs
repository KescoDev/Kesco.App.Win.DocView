using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original relation procedure/trigger effects, exact receipts and deletion on the rollback-only synthetic stand.</summary>
[Collection("SQL stand")]
public sealed class DocumentLinksSqlStandTests
{
    [SqlStandFact]
    public async Task GeneralCreateReadDeleteUsesActualRelationIdAndBothAuthorizedEndpoints()
    {
        await using var db = await Fixture.CreateAsync(); var properties = new DocumentPropertyService(new SqlDocumentPropertyStore(db), NullLogger<DocumentPropertyService>.Instance);
        var service = new DocumentLinkService(new SqlDocumentLinkStore(db, db), properties, NullLogger<DocumentLinkService>.Instance);
        var root = new DocumentLinkScope(new WorkDocumentContext(new(1)), 125); var target = new DocumentLinkScope(new DocumentNodeContext(126), 126);
        var rootSnapshot = (await properties.ReadAsync(root.Origin, root.DocumentId, default))!;
        var targetSnapshot = (await properties.ReadAsync(target.Origin, target.DocumentId, default))!;
        var direction = DocumentLinkRules.CanChooseDirection(rootSnapshot, targetSnapshot, CatalogLinkDirection.Results) ? CatalogLinkDirection.Results : CatalogLinkDirection.Bases;
        var proposal = new DocumentLinkProposal(root, target, direction); var review = (await service.ReviewAsync(proposal, default))!;
        Assert.Equal(DocumentLinkCheck.Available, review.Check);
        var added = await service.AddAsync(review, default); Assert.Equal(DocumentLinkOutcome.Committed, added.Outcome);
        var relation = Assert.Single(added.Changes).After!; Assert.True(relation.Id > 0); Assert.Null(relation.FieldId);
        Assert.Equal(proposal.ParentId, relation.ParentId); Assert.Equal(proposal.ChildId, relation.ChildId);
        var selected = await service.ReadAsync(root, relation.Id, default); Assert.NotNull(selected); Assert.Equal(relation, selected.Relation);
        var removed = await service.DeleteAsync(selected, default); Assert.Equal(DocumentLinkOutcome.Committed, removed.Outcome);
        Assert.Equal(relation, Assert.Single(removed.Changes).Before); Assert.Null(removed.Changes[0].After); Assert.Null(await service.ReadAsync(root, relation.Id, default));
    }
    [SqlStandFact]
    public async Task DirectReverseAndIndirectCyclesAreClassifiedWithoutWritingAgain()
    {
        await using var db = await Fixture.CreateAsync(); var service = Service(db);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET ДатаДокумента = NULL
            WHERE КодДокумента IN (125, 126, 127)
            """);
        await AddAsync(service, 125, 126); await AddAsync(service, 126, 127);
        Assert.Equal(DocumentLinkCheck.Duplicate, (await ReviewAsync(service, 125, 126)).Check);
        Assert.Equal(DocumentLinkCheck.Reverse, (await ReviewAsync(service, 126, 125)).Check);
        var cycle = await ReviewAsync(service, 127, 125); Assert.Equal(DocumentLinkCheck.Cycle, cycle.Check);
        Assert.Equal(DocumentLinkOutcome.Denied, (await service.AddAsync(cycle, default)).Outcome);
    }
    [SqlStandFact]
    public async Task RecheckedCreationUsesOriginalDuplicateResultAndReturnsNoInventedReceipt()
    {
        await using var db = await Fixture.CreateAsync(); var service = Service(db); var review = await ReviewAsync(service, 125, 126);
        var first = await service.AddAsync(review, default); Assert.Equal(DocumentLinkOutcome.Committed, first.Outcome);
        var second = await service.AddAsync(review, default); Assert.Equal(DocumentLinkOutcome.Obstructed, second.Outcome);
        Assert.Equal(DocumentLinkCheck.Duplicate, second.Check); Assert.Empty(second.Changes);
    }
    [SqlStandFact]
    public async Task StaleEndpointRevisionRejectsCreationEvenWithUnchangedTimestamp()
    {
        await using var db = await Fixture.CreateAsync(); var service = Service(db); var review = await ReviewAsync(service, 125, 126);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET Описание = N'DOCVIEW-TEST-v1:B11 link race',
            Изменено = @At
            WHERE КодДокумента = 126
            """, new { At = review.Target.ModifiedAt });
        var result = await service.AddAsync(review, default); Assert.Equal(DocumentLinkOutcome.Conflict, result.Outcome); Assert.Empty(result.Changes);
    }
    [SqlStandFact]
    public async Task ExactGeneralOrderExchangeIsAtomicAndStaleDeletionCannotRemoveIt()
    {
        await using var db = await Fixture.CreateAsync(); var service = Service(db);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET ДатаДокумента = NULL
            WHERE КодДокумента IN (125, 126, 127)
            """);
        var first = await AddAsync(service, 125, 126); var second = await AddAsync(service, 125, 127);
        var root = Scope(125); var a = (await service.ReadAsync(root, first.Id, default))!; var b = (await service.ReadAsync(root, second.Id, default))!;
        Assert.NotEqual(a.Relation.ChildOrder, b.Relation.ChildOrder);
        var swapped = await service.SwapAsync(a, b, default); Assert.Equal(DocumentLinkOutcome.Committed, swapped.Outcome); Assert.Equal(2, swapped.Changes.Length);
        var actualA = (await service.ReadAsync(root, first.Id, default))!; var actualB = (await service.ReadAsync(root, second.Id, default))!;
        Assert.Equal(b.Relation.ChildOrder, actualA.Relation.ChildOrder); Assert.Equal(a.Relation.ChildOrder, actualB.Relation.ChildOrder);
        Assert.Equal(DocumentLinkOutcome.Conflict, (await service.DeleteAsync(a, default)).Outcome);
        Assert.NotNull(await service.ReadAsync(root, first.Id, default));
    }
    private static DocumentLinkService Service(Fixture db) => new(new SqlDocumentLinkStore(db, db),
        new(new SqlDocumentPropertyStore(db), NullLogger<DocumentPropertyService>.Instance), NullLogger<DocumentLinkService>.Instance);
    private static DocumentLinkScope Scope(int id) => new(new DocumentNodeContext(id), id);
    private static async Task<DocumentLinkReview> ReviewAsync(DocumentLinkService service, int root, int target)
    {
        var forward = (await service.ReviewAsync(new(Scope(root), Scope(target), CatalogLinkDirection.Results), default))!;
        return forward.Check == DocumentLinkCheck.DateOrder
            ? (await service.ReviewAsync(new(Scope(root), Scope(target), CatalogLinkDirection.Bases), default))! : forward;
    }
    private static async Task<DocumentLinkRelation> AddAsync(DocumentLinkService service, int root, int target)
    {
        var receipt = await service.AddAsync(await ReviewAsync(service, root, target), default);
        Assert.Equal(DocumentLinkOutcome.Committed, receipt.Outcome); return Assert.Single(receipt.Changes).After!;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OriginalMakeCommitWithLostResponseOrFailedReadNeverInventsReceiptOrRepeatsRpc(bool loseResponse)
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET ДатаДокумента = NULL
            WHERE КодДокумента IN (125, 126)
            """);
        var boundary = new FaultBoundary(db, loseResponse);
        var properties = new DocumentPropertyService(new SqlDocumentPropertyStore(db), NullLogger<DocumentPropertyService>.Instance);
        var service = new DocumentLinkService(new SqlDocumentLinkStore(boundary, boundary), properties, NullLogger<DocumentLinkService>.Instance);
        var review = (await service.ReviewAsync(new(Scope(125), Scope(126), CatalogLinkDirection.Results), default))!;
        Assert.Equal(DocumentLinkCheck.Available, review.Check);
        var error = await Assert.ThrowsAsync<DocumentLinkException>(() => service.AddAsync(review, default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(1, boundary.MakeCalls);
        var actual = await db.QueryAsync<int>("Test.LinkActual", """
            SELECT КодСвязиДокументов
            FROM dbo.СвязиДокументов
            WHERE КодДокументаОснования = 125
            AND КодДокументаВытекающего = 126
            AND КодПоляДокумента IS NULL;
            """, null, default);
        Assert.True(Assert.Single(actual) > 0);
    }

    /// <summary>Fails after actual original RPC effects inside external rollback isolation; exposes no native transaction API.</summary>
    private sealed class FaultBoundary(Fixture inner, bool loseResponse) : INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor
    {
        internal int MakeCalls { get; private set; }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            if (name == "Links.Add.Receipt") throw new DatabaseFailureException(DatabaseFailureKind.Unavailable, Guid.NewGuid(), false);
            return inner.QueryAsync<T>(name, sql, parameters, token, type);
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) =>
            inner.ExecuteNonAtomicAsync<T>(name, sql, parameters, token, type);
        public async Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string name, string procedure,
            ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            var result = await inner.ExecuteProcedureAsync(name, procedure, parameters, token);
            if (procedure == "sp_MakeDocsLink")
            {
                MakeCalls++; Assert.Equal(4, parameters.Length);
                Assert.Equal("@ParentDocID", parameters[0].Name); Assert.Equal("@ChildDocID", parameters[1].Name);
                Assert.Equal("@FildID", parameters[2].Name); Assert.IsType<DBNull>(parameters[2].Value);
                Assert.All(parameters, parameter => { Assert.Equal(SqlDbType.Int, parameter.Type); Assert.Null(parameter.Size); });
                if (loseResponse) throw new DatabaseNonQueryException(new(DatabaseFailureKind.Unavailable, result.OperationId, true), result.Outputs);
            }
            return result;
        }
    }
}
