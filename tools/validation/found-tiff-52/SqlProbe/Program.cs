using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Domain;
using Microsoft.Extensions.Logging;

if (args.Length != 1) return 2;
string root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs"), Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
using var logs = DocViewLoggingComposition.CreateFactory(sink);
var watch = Stopwatch.StartNew(); bool passed = false, earlyCancel = false; string? failure = null; int? applied = null;
var activity = new List<DatabaseActivityChange>();
using var observation = DatabaseActivity.ObserveChanges(change => { lock (activity) activity.Add(change); return Task.CompletedTask; });
bool normalDrained = false, cancelDrained = false; long normalMs = 0;
try
{
    var configuration = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents];
    var executor = configuration.CreateExecutor(logs.CreateLogger<SqlDatabaseExecutor>(), readOnlyMetadataProbe: true);
    applied = (int)typeof(SqlDatabaseExecutor).GetField("commandTimeoutSeconds", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(executor)!;
    if (applied != 120) throw new InvalidOperationException("Configured explicit command override prevents default120 proof.");
    using var safety = new CancellationTokenSource(TimeSpan.FromSeconds(100));
    // Actual A service owns its registered30s budget. Only its read adapter is controlled;
    // the merged executor runs one real35s read-only SQL command, not the product property query.
    var adapter = new ControlledPropertyRead(executor);
    var service = new DocumentPropertyService(adapter, logs.CreateLogger<DocumentPropertyService>());
    await service.ReadAsync(new DocumentNodeContext(1), 1, safety.Token);
    normalMs = watch.ElapsedMilliseconds;
    normalDrained = DatabaseActivity.ActiveCount == 0;
    passed = adapter.NormalResponse && normalDrained && normalMs >= 35000 && normalMs < 120000;
    using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
    adapter.EarlyCancel = true;
    try { await service.ReadAsync(new DocumentNodeContext(1), 1, caller.Token); }
    catch (OperationCanceledException) when (caller.IsCancellationRequested) { earlyCancel = true; }
    cancelDrained = DatabaseActivity.ActiveCount == 0;
}
catch (Exception error) { failure = error is DatabaseFailureException db ? error.GetType().Name + "/" + db.Kind : error.GetType().Name; }
File.WriteAllText(Path.Combine(root, "sql-proof.json"), JsonSerializer.Serialize(new { Passed = passed && earlyCancel && cancelDrained, AppliedCommandTimeoutSeconds = applied,
    ReadOnly = true, WaitSeconds = 35, OuterNonSqlBudgetSeconds = 30, CallerCancellationConfirmed = earlyCancel, ElapsedMs = watch.ElapsedMilliseconds,
    Failure = failure, ConnectionValuesPublished = false, ActualAService = nameof(DocumentPropertyService), ControlledReadAdapter = true,
    ProductPropertySqlAcceptance = false, NormalMs = normalMs, NormalCleanupDrained = normalDrained, CancelCleanupDrained = cancelDrained,
    Activity = activity.ToArray() }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(passed && earlyCancel && cancelDrained ? "SQL120_READ_ONLY_PASS" : "SQL120_READ_ONLY_NOT_VERIFIED: " + failure);
return passed && earlyCancel && cancelDrained ? 0 : 1;

sealed class ControlledPropertyRead(SqlDatabaseExecutor executor) : IDocumentPropertyStore
{
    internal bool EarlyCancel, NormalResponse;
    public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
    {
        var rows = await executor.QueryAsync<int>(EarlyCancel ? "A55.ReadOnly.EarlyCancel" : "A55.ReadOnly.TimeoutBudget",
            EarlyCancel ? "WAITFOR DELAY '00:00:05'; SELECT CAST(1 AS int) AS Value" : "WAITFOR DELAY '00:00:35'; SELECT CAST(1 AS int) AS Value", null, token);
        NormalResponse = rows.SequenceEqual(new[] { 1 });
        return null; // Do not manufacture an authorized document snapshot from a timing probe.
    }
    public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token) => throw new NotSupportedException();
    public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new NotSupportedException("Read-only timing probe");
}
