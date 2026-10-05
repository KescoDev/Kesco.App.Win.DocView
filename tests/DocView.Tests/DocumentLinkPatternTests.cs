using System.Collections.Immutable;
using System.Data;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

/// <summary>Original native check return/parameter contracts and refusal to invent a desktop field-link write route.</summary>
public sealed class DocumentLinkPatternTests
{
    private static DocumentLinkProposal Proposal(int? field = null) =>
        new(new(new DocumentNodeContext(125), 125), new(new DocumentNodeContext(126), 126), CatalogLinkDirection.Results, field);

    [Theory]
    [InlineData(0, DocumentLinkCheck.Available)]
    [InlineData(1, DocumentLinkCheck.Duplicate)]
    [InlineData(2, DocumentLinkCheck.Reverse)]
    [InlineData(3, DocumentLinkCheck.Cycle)]
    public async Task OnlyOriginalCompletedReturnCodesClassifyGraph(int value, DocumentLinkCheck expected)
    {
        var boundary = new ReturnBoundary(value);
        Assert.Equal(expected, await new SqlDocumentLinkStore(boundary, boundary).CheckAsync(Proposal(), default));
        Assert.Equal(1, boundary.CheckCalls);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(4, false)]
    public async Task MissingNullOrUnknownReturnIsNeverInsertPermission(int? value, bool missing)
    {
        var boundary = new ReturnBoundary(value, missing);
        await Assert.ThrowsAsync<InvalidDataException>(() => new SqlDocumentLinkStore(boundary, boundary).CheckAsync(Proposal(), default));
        Assert.Equal(1, boundary.CheckCalls);
    }

    [Fact]
    public async Task NativeFieldCreationAndSelfRelationAreRejectedBeforeDatabaseAccess()
    {
        var boundary = new ReturnBoundary(0);
        var store = new SqlDocumentLinkStore(boundary, boundary);
        Assert.Equal(DocumentLinkCheck.Denied, await store.CheckAsync(Proposal(677), default));
        var self = Proposal() with { Target = Proposal().Root };
        Assert.Equal(DocumentLinkCheck.Self, await store.CheckAsync(self, default));
        Assert.Equal(0, boundary.Reads); Assert.Equal(0, boundary.CheckCalls);
    }

    /// <summary>Exposes no transaction API and returns only original graph observations; any unexpected mutation fails.</summary>
    private sealed class ReturnBoundary(int? value, bool missing = false) : INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor
    {
        internal int CheckCalls { get; private set; }
        internal int Reads { get; private set; }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token,
            CommandType type = CommandType.Text)
        {
            Assert.Equal("Links.Check.Scope", name); Assert.Equal(typeof(int), typeof(T)); Reads++;
            return Task.FromResult((IReadOnlyList<T>)(object)new[] { 1 });
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token,
            CommandType type = CommandType.Text) => throw new InvalidOperationException("A graph check must not mutate persistent data.");
        public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string name, string procedure,
            ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            Assert.Equal("Links.Check", name); Assert.Equal("sp_CheckDocsLink", procedure); CheckCalls++;
            Assert.Equal(3, parameters.Length);
            Assert.Equal("@КодДокументаОснования", parameters[0].Name); Assert.Equal(125, parameters[0].Value);
            Assert.Equal("@КодДокументаВытекающего", parameters[1].Name); Assert.Equal(126, parameters[1].Value);
            Assert.Equal("@ReturnValue", parameters[2].Name); Assert.Equal(ParameterDirection.ReturnValue, parameters[2].Direction);
            Assert.All(parameters, parameter => { Assert.Equal(SqlDbType.Int, parameter.Type); Assert.Null(parameter.Size); });
            Assert.All(parameters.Take(2), parameter => Assert.Equal(ParameterDirection.Input, parameter.Direction));
            ImmutableArray<DatabaseParameterObservation> outputs = missing ? [] : [new("@ReturnValue", value)];
            return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, outputs));
        }
    }
}
