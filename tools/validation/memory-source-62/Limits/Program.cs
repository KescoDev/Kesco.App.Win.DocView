using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using DocView.Application;
using DocView.Infrastructure;

if (args.Length < 3) throw new ArgumentException("worker output-json oversized-file...");
string worker = Path.GetFullPath(args[0]); var rows = new List<object>();
foreach (string path in args.Skip(2))
{
    long bytes = new FileInfo(path).Length;
    var standard = new SourceSnapshotBudget(new());
    try
    {
        using var unexpected = (IDisposable)await Admit(path, bytes, standard);
        throw new Exception("The oversized fixture was unexpectedly admitted by default limits.");
    }
    catch (PreviewException error)
    {
        if (standard.ReservedBytes != 0 || standard.SourceReadBytes != 0 || standard.ActiveReaderProcessIds.Count != 0) throw new Exception("Default rejection leaked/read source bytes.");
        rows.Add(new { Fixture = Path.GetFileName(path), Mode = "DefaultRefusal", Bytes = bytes, standard.SourceOpenCount,
            standard.SourceReadBytes, standard.ReservedBytes, Message = error.Message });
    }
    var configured = new SourceSnapshotBudget(new(1536L * 1024 * 1024, 1024L * 1024 * 1024));
    var watch = Stopwatch.StartNew();
    using (var source = (IDisposable)await Admit(path, bytes, configured))
    {
        if (configured.SourceReadBytes != bytes || configured.ReservedBytes != bytes || configured.AdmittedSnapshots != 1)
            throw new Exception("Configured admission was not exact.");
    }
    if (configured.ReservedBytes != 0 || configured.ActiveReaderProcessIds.Count != 0) throw new Exception("Configured release leaked.");
    rows.Add(new { Fixture = Path.GetFileName(path), Mode = "ConfiguredAdmissionOnly", Bytes = bytes,
        Milliseconds = watch.Elapsed.TotalMilliseconds, configured.SourceOpenCount, configured.SourceReadBytes, configured.PeakBytes,
        configured.ReservedBytes, ConfiguredTotalMiB = 1536, ConfiguredSingleMiB = 1024, FullPageDecode = "NOT_RUN" });
}
File.WriteAllText(args[1], JsonSerializer.Serialize(new { Results = rows, SourceCacheFilesCreated = 0,
    Scope = "Actual isolated source-admission method; no render or UI; no changes to application defaults" }, new JsonSerializerOptions { WriteIndented = true }));

async Task<object> Admit(string path, long bytes, SourceSnapshotBudget budget)
{
    var type = typeof(ProcessPageRenderer).Assembly.GetType("DocView.Infrastructure.SourceSnapshot")!;
    var method = type.GetMethod("LoadFromWorkerAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
    var task = (Task)method.Invoke(null, [Guid.NewGuid(), new[] { Path.GetFullPath(path) }, budget, worker, CancellationToken.None, bytes, null])!;
    await task;
    return task.GetType().GetProperty("Result")!.GetValue(task)!;
}
