using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;

namespace DocView.Tests;

public sealed class StampCatalogSqlContractTests
{
    [Fact]
    public async Task CreateUsesOriginalImageWireTypeAndRightsRuleAndNameTransactionBoundaries()
    {
        var sql = new Recorder(); var store = new SqlDocumentStampMaintenanceStore(sql, sql);
        byte[] bmp = new byte[58]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
        var result = await new DocumentStampMaintenanceService(store).SaveAsync(Guid.NewGuid(), 7, null, "RU", "EN", bmp, _ => Task.FromResult(true), default);
        Assert.Equal(StampMaintenanceOutcome.Completed, result.Outcome);
        Assert.Equal(new[] { "scalar", "transaction", "transaction", "nonquery", "nonquery" }, sql.Batches.Select(x => x.Kind));
        var create = Assert.Single(sql.Batches[0].Commands); SqlTokenAssert.Contains("INSERT INTO Штампы", create.Sql); SqlTokenAssert.Contains("SELECT SCOPE_IDENTITY()", create.Sql);
        Assert.Equal(bmp, create.Stamp.ToArray()); Assert.Equal(new[] { SqlDbType.NVarChar, SqlDbType.VarChar }, create.Parameters.Select(p => p.Type));
        var rights = sql.Batches[1].Commands; Assert.Equal(2, rights.Length); Assert.StartsWith("DELETE vwПраваШтампы", rights[0].Sql); Assert.StartsWith("INSERT vwПраваШтампы", rights[1].Sql);
        Assert.Equal(SqlDbType.Bit, rights[1].Parameters.Single(p => p.Name == "@EnableProxies").Type);
        var rule = Assert.Single(sql.Batches[2].Commands); Assert.StartsWith("INSERT ПраваНаУстановкуШтампов", rule.Sql);
        Assert.Equal(DBNull.Value, rule.Parameters.Single(p => p.Name == "@DocType").Value); Assert.Equal(DBNull.Value, rule.Parameters.Single(p => p.Name == "@PersId").Value);
        Assert.Equal("""
            UPDATE Штампы SET Штамп = @Value
            WHERE КодШтампа = @ID
            """, Assert.Single(sql.Batches[3].Commands).Sql);
        Assert.Equal("""
            UPDATE Штампы SET ШтампEn = @Value
            WHERE КодШтампа = @ID
            """, Assert.Single(sql.Batches[4].Commands).Sql);
        Assert.Equal(SqlDbType.NVarChar, sql.Batches[3].Commands[0].Parameters[0].Type); Assert.Equal(SqlDbType.VarChar, sql.Batches[4].Commands[0].Parameters[0].Type);
    }
    [Fact]
    public async Task UnconfirmedUpdateDoesNotGrantRightsOrReturnSuccess()
    {
        var sql = new Recorder { Affected = 0 }; var store = new SqlDocumentStampMaintenanceStore(sql, sql);
        byte[] bmp = new byte[58]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
        var result = await new DocumentStampMaintenanceService(store).SaveAsync(Guid.NewGuid(), 7, 12, "RU", "EN", bmp, _ => Task.FromResult(true), default);
        Assert.Equal(StampMaintenanceOutcome.Unknown, result.Outcome); Assert.Equal(StampMaintenanceStage.None, result.Confirmed);
        Assert.Single(sql.Batches); Assert.Equal("nonquery", sql.Batches[0].Kind); SqlTokenAssert.Contains("WHERE КодШтампа=@Id", sql.Batches[0].Commands[0].Sql);
    }
    private sealed class Recorder : IOriginalStampSqlExecutor, IDatabaseExecutor
    {
        internal readonly List<(string Kind, ImmutableArray<OriginalStampSqlCommand> Commands)> Batches = [];
        internal int Affected = 1;
        public Task<object?> ExecuteStampScalarAsync(OriginalStampSqlCommand command, CancellationToken token) { Batches.Add(("scalar", [command])); return Task.FromResult<object?>(12m); }
        public Task<int> ExecuteStampNonQueryAsync(OriginalStampSqlCommand command, CancellationToken token) { Batches.Add(("nonquery", [command])); return Task.FromResult(Affected); }
        public Task ExecuteStampTransactionAsync(ImmutableArray<OriginalStampSqlCommand> commands, CancellationToken token) { Batches.Add(("transaction", commands)); return Task.CompletedTask; }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text) => throw new InvalidOperationException("No SQL connection in this contract test.");
    }
}
