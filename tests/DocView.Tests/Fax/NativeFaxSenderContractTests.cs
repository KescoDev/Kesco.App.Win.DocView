using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;

namespace DocView.Tests.Fax;

public sealed class NativeFaxSenderContractTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(42)]
    public async Task ExactOriginalRpcOptionalCodeAndZeroReturnDoNotInventJobIdentity(int image)
    {
        var database = new Database(); var source = new Prepared(image);
        var sender = new SqlLegacyFaxSender(database, 7, true);
        var result = await sender.SubmitAsync(source, default);
        Assert.Equal(DeliveryState.Unknown, result.State); Assert.Null(result.RemoteId);
        Assert.Equal("master.dbo.sp_SendFax", database.Procedure);
        Assert.Equal(image == 0 ? 6 : 7, database.Parameters.Length);
        Assert.Equal(SqlDbType.Int, database.Parameters.Single(x => x.Name == "@КодАрхиваИзображений").Type);
        Assert.Equal(SqlDbType.NVarChar, database.Parameters.Single(x => x.Name == "@RecipientName").Type);
        Assert.Equal(SqlDbType.VarChar, database.Parameters.Single(x => x.Name == "@FAXnumber").Type);
        Assert.Equal(SqlDbType.NVarChar, database.Parameters.Single(x => x.Name == "@Subject").Type);
        Assert.Equal(SqlDbType.VarChar, database.Parameters.Single(x => x.Name == "@FileName").Type);
        Assert.Equal(ParameterDirection.ReturnValue, database.Parameters.Single(x => x.Name == "@Status").Direction);
        Assert.All(database.Parameters, x => Assert.Null(x.Size));
        if (image == 0) Assert.DoesNotContain(database.Parameters, x => x.Name == "@Code");
        else Assert.Equal(image, database.Parameters.Single(x => x.Name == "@Code").Value);
        Assert.Equal(DeliveryState.Unknown, (await sender.ReconcileAsync(source.Request.IntentId, 7, default)).State);
        Assert.False(await sender.CancelAsync("unknown", default)); Assert.Equal(1, database.Calls);
    }

    [Fact]
    public async Task DisabledNativeSenderNeverTouchesDatabase()
    {
        var database = new Database(); var result = await new SqlLegacyFaxSender(database, 7).SubmitAsync(new Prepared(0), default);
        Assert.Equal(DeliveryState.NotStarted, result.State); Assert.Equal(DeliveryIssue.Unavailable, result.Issue);
        Assert.Equal(0, database.Calls);
    }

    private sealed class Prepared(int image) : IPreparedLegacyFax
    {
        public FaxSendRequest Request { get; } = new(Guid.NewGuid(), 7, 1, Guid.NewGuid(), "Synthetic recipient", "TEST", "Synthetic subject");
        public int ImageArchiveId => 10;
        public string ServerFileName => "synthetic.tif";
        public int DocumentImageId => image;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }

    private sealed class Database : INonQueryDatabaseExecutor
    {
        internal string? Procedure;
        internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        internal int Calls;
        public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string operationName, string procedureName,
            ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            Calls++; Procedure = procedureName; Parameters = parameters;
            return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), -1, [new("@Status", 0)]));
        }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken token,
            CommandType commandType = CommandType.Text) => throw new InvalidOperationException("No replacement SQL batch is permitted.");
    }
}
