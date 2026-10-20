using System.Reflection;
using System.Text.Json;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

if (args.Length != 4) throw new ArgumentException("worker tiff pdf output-json");
if (Environment.GetEnvironmentVariable("DOCVIEW_SOURCE_SNAPSHOT_TOTAL_MIB") is not null ||
    Environment.GetEnvironmentVariable("DOCVIEW_SOURCE_SNAPSHOT_FILE_MIB") is not null)
    throw new InvalidOperationException("Default profile proof requires absent overrides.");
string worker = Path.GetFullPath(args[0]), tif = Path.GetFullPath(args[1]), pdf = Path.GetFullPath(args[2]);
var budget = SourceSnapshotBudget.Shared;
if (budget.Options.MaximumFileBytes != 1024L * 1024 * 1024 || budget.Options.TotalBytes != 2048L * 1024 * 1024)
    throw new InvalidOperationException("Unexpected default configuration.");
var type = typeof(ProcessPageRenderer).Assembly.GetType("DocView.Infrastructure.SourceSnapshot")!;
var load = type.GetMethod("LoadFromWorkerAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
var log = new Capture(); var stages = new List<object>(); var owned = new List<IDisposable>();
void Sample(string stage) => stages.Add(MemorySample.Capture(stage, [], budget.ReservedBytes));
async Task<IDisposable> Admit(string path, SourceSnapshotBudget quota, CancellationToken token = default)
{
    object?[] values = load.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
    values[0] = Guid.NewGuid(); values[1] = new[] { path }; values[2] = quota; values[3] = worker; values[4] = token;
    values[5] = new FileInfo(path).Length;
    int diagnostics = Array.FindIndex(load.GetParameters(), p => p.Name == "diagnostics");
    if (diagnostics >= 0) values[diagnostics] = log;
    Task pending;
    try { pending = (Task)load.Invoke(null, values)!; }
    catch (TargetInvocationException e) when (e.InnerException is not null) { throw e.InnerException; }
    await pending;
    return (IDisposable)pending.GetType().GetProperty("Result")!.GetValue(pending)!;
}
Sample("before");
try
{
    var first = await Admit(tif, budget); owned.Add(first); Sample("first-source");
    var borrow = (IDisposable)type.GetMethod("Borrow", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(first, [CancellationToken.None])!;
    owned.Add(borrow);
    var second = await Admit(pdf, budget); owned.Add(second); Sample("second-source");
    first.Dispose();
    if (budget.ReservedBytes != new FileInfo(tif).Length + new FileInfo(pdf).Length) throw new Exception("Retired source lost active lease accounting.");
    var replacement = await Admit(tif, budget); owned.Add(replacement); Sample("old-and-new-generation");
    long expectedPeak = 2 * new FileInfo(tif).Length + new FileInfo(pdf).Length;
    if (budget.ReservedBytes != expectedPeak || budget.PeakBytes != expectedPeak) throw new Exception("Generation peak incorrectly accounted.");
    borrow.Dispose(); second.Dispose(); replacement.Dispose(); Sample("after-release");
    if (budget.ReservedBytes != 0 || budget.ActiveReaderProcessIds.Count != 0) throw new Exception("Source release leaked.");
    using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
    try { using var unexpected = await Admit(tif, budget, cancelled.Token); throw new Exception("Cancellation ignored."); }
    catch (OperationCanceledException) { }
    var tiny = new SourceSnapshotBudget(new(1024 * 1024, 1024 * 1024));
    try { using var unexpected = await Admit(tif, tiny); throw new Exception("Quota ignored."); }
    catch (PreviewException) { }
    if (tiny.ReservedBytes != 0 || tiny.SourceReadBytes != 0) throw new Exception("Quota failure read source or leaked.");
    File.WriteAllText(args[3], JsonSerializer.Serialize(new { Success = true, Mode = "No environment overrides; source admission only, GUI is separate",
        budget.Options, budget.PeakBytes, budget.SourceReadBytes, budget.SourceOpenCount, budget.ReservedBytes,
        budget.RetiredSnapshots, budget.ReleasedSnapshots, Stages = stages, Logs = log.Messages,
        SmallQuotaRefusal = true, Cancellation = true, FullMegaDecode = "NOT_RUN", SourceCacheFilesCreated = 0,
        SourceCacheObservation = "Read pipeline inspection; no global filesystem trace", RealSql = false }, new JsonSerializerOptions { WriteIndented = true }));
}
finally { foreach (var item in owned.AsEnumerable().Reverse()) item.Dispose(); }

sealed class Capture : ILogger
{
    internal readonly List<string> Messages = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, error));
}
