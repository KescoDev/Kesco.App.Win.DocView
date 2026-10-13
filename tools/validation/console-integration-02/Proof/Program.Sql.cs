using System.Data;
using System.IO;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using Microsoft.Extensions.Logging.Abstractions;
using Dapper;

internal static partial class Program
{
    private static async Task<int> SqlAsync(string root)
    {
        var collector = new SqlCollector(); var checks = new List<string>(); string? failure = null;
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(50));
            var executor = new SqlDatabaseExecutor("Server=localhost;Database=master;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5",
                NullLogger<SqlDatabaseExecutor>.Instance, commandTimeoutSeconds: 3, management: collector);
            using var span = new ManagementOperationSpan(collector, "ControlledRead", "Roundtrip");
            var result = await executor.QueryAsync<int>("ConsoleProof.Success", "SELECT @value", new { value = 7 }, deadline.Token);
            if (result.Single() != 7) throw new InvalidOperationException("ReadOnlyValue");
            checks.Add("RealQuerySuccess");
            try { await executor.QueryAsync<int>("ConsoleProof.Error", "RAISERROR('CONSOLE02_CONTROLLED_ERROR',16,1)", null, deadline.Token); throw new InvalidOperationException("ErrorNotThrown"); }
            catch (DatabaseFailureException) { checks.Add("RealQueryError"); }
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token); cancel.CancelAfter(300);
            try { await executor.QueryAsync<int>("ConsoleProof.Cancel", "WAITFOR DELAY '00:00:05'; SELECT 1", null, cancel.Token); throw new InvalidOperationException("CancelNotThrown"); }
            catch (OperationCanceledException) { checks.Add("RealQueryCancellation"); }
            await executor.ExecuteTextAsync("ConsoleProof.NonQuery", "SELECT @value", [new("@value", SqlDbType.Int, 7)], deadline.Token);
            checks.Add("RealOriginalTextNonQuery");
            var scalar = await executor.ExecuteStampScalarAsync(new("SELECT @value", [new("@value", SqlDbType.Int, 8)]), deadline.Token);
            if (Convert.ToInt32(scalar) != 8) throw new InvalidOperationException("ScalarValue");
            checks.Add("RealOriginalScalar");
            var parameters = new DynamicParameters();
            parameters.Add("@stmt", """
                SET @result = 9;

                SELECT @result
                """, DbType.String);
            parameters.Add("@params", "@result int OUTPUT", DbType.String);
            parameters.Add("@result", dbType: DbType.Int32, direction: ParameterDirection.Output);
            var rpc = await executor.QueryAsync<int>("ConsoleProof.DapperRpc", "sp_executesql", parameters, deadline.Token, CommandType.StoredProcedure);
            if (rpc.Single() != 9 || parameters.Get<int>("@result") != 9) throw new InvalidOperationException("OriginalDapperOutputCallbackChanged");
            var rpcObservation = collector.Commands.Last();
            string? resultName = rpcObservation.ParameterTypes.Keys.SingleOrDefault(x => x.TrimStart('@') == "result");
            if (resultName is null || rpcObservation.ParameterDirections?.GetValueOrDefault(resultName) != "Output" || rpcObservation.ParameterValues?.GetValueOrDefault(resultName) != "9")
                throw new InvalidOperationException("ActualDapperMetadataNotObserved");
            checks.Add("ActualDapperOutputDirectionsAndProviderTypes");
            var bounded = await executor.ReadProcedureAsync<int>("ConsoleProof.Bounded", "sp_executesql", [new("@stmt", SqlDbType.NVarChar, "SELECT 10")], 4, deadline.Token);
            if (bounded.Single() != 10) throw new InvalidOperationException("BoundedReadValue");
            checks.Add("RealOriginalBoundedProcedure");
            await executor.ExecuteProcedureAsync("ConsoleProof.RpcNonQuery", "sp_executesql", [new("@stmt", SqlDbType.NVarChar, "SELECT 11")], deadline.Token);
            checks.Add("RealOriginalRpcNonQuery");
            await executor.ExecuteStampTransactionAsync([new("SELECT 12", []), new("SELECT 13", [])], deadline.Token);
            checks.Add("DistinctActualCommandsInOriginalTransaction");
            foreach (var pair in collector.Commands.GroupBy(x => x.CommandId))
                if (pair.Count() != 2 || pair.First().Outcome != OperationOutcome.Active || pair.Last().Outcome == OperationOutcome.Active || pair.Any(x => x.OperationId != ManagementOperationSpan.CurrentId))
                    throw new InvalidOperationException("UniqueActiveFinalCorrelation");
            if (!collector.Commands.Any(x => x.Outcome == OperationOutcome.Cancelled) || !collector.Commands.Any(x => x.Outcome == OperationOutcome.Error)) throw new InvalidOperationException("MissingOutcomes");
            checks.Add("UniqueIdsActiveTerminalCorrelation"); span.End(OperationOutcome.Success);
        }
        catch (Exception error) { failure = error.GetType().Name + ": " + error.Message; }
        File.WriteAllText(Path.Combine(root, "real-sql.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure, Checks = checks, CommandCount = collector.Commands.Count / 2,
            ControlledLocalhostMaster = true, SchemaChanges = false, BusinessWrites = false }));
        return failure is null ? 0 : 1;
    }
    private sealed class SqlCollector : IManagementDiagnostics
    {
        internal readonly List<SqlCommandObservation> Commands = [];
        public void PublishSql(SqlCommandObservation value) { lock (Commands) Commands.Add(value); }
        public void PublishOperation(OperationObservation value) { }
        public void UiHeartbeat() { }
        public void SetWorkload(int workers, int queuedWork) { }
    }
}
