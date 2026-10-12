using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

if (args.Length != 1) return 2;
string root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs"), Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
using var logs = DocViewLoggingComposition.CreateFactory(sink);
var watch = Stopwatch.StartNew(); bool passed = false, earlyCancel = false; string? failure = null; int? applied = null;
try
{
    var configuration = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents];
    var executor = configuration.CreateExecutor(logs.CreateLogger<SqlDatabaseExecutor>(), readOnlyMetadataProbe: true);
    applied = (int)typeof(SqlDatabaseExecutor).GetField("commandTimeoutSeconds", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(executor)!;
    if (applied != 120) throw new InvalidOperationException("Configured explicit command override prevents default120 proof.");
    using var safety = new CancellationTokenSource(TimeSpan.FromSeconds(100));
    using (var outside = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30)))
    using (var linked = CancellationTokenSource.CreateLinkedTokenSource(safety.Token, outside.Token))
    {
        // No database mutation. A single bounded wait proves that the old30-second outer clock does not truncate SQL.
        var rows = await executor.QueryAsync<int>("B52.ReadOnly.TimeoutBudget", "WAITFOR DELAY '00:00:35'; SELECT CAST(1 AS int) AS Value", null, linked.Token);
        passed = rows.SequenceEqual(new[] { 1 }) && !outside.IsCancellationRequested && watch.Elapsed.TotalSeconds >= 35;
    }
    using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
    try { await executor.QueryAsync<int>("B52.ReadOnly.EarlyCancel", "WAITFOR DELAY '00:00:05'; SELECT CAST(1 AS int) AS Value", null, caller.Token); }
    catch (OperationCanceledException) when (caller.IsCancellationRequested) { earlyCancel = true; }
}
catch (Exception error) { failure = error is DatabaseFailureException db ? error.GetType().Name + "/" + db.Kind : error.GetType().Name; }
File.WriteAllText(Path.Combine(root, "sql-proof.json"), JsonSerializer.Serialize(new { Passed = passed && earlyCancel, AppliedCommandTimeoutSeconds = applied,
    ReadOnly = true, WaitSeconds = 35, OuterNonSqlBudgetSeconds = 30, CallerCancellationConfirmed = earlyCancel, ElapsedMs = watch.ElapsedMilliseconds,
    Failure = failure, ConnectionValuesPublished = false }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(passed && earlyCancel ? "SQL120_READ_ONLY_PASS" : "SQL120_READ_ONLY_NOT_VERIFIED: " + failure);
return passed && earlyCancel ? 0 : 1;
