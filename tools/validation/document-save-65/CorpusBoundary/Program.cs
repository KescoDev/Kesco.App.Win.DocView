using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

if (args.Length != 4) throw new ArgumentException("Native worker, one corpus source, new output directory, pinned input inventory required.");
string worker = Path.GetFullPath(args[0]), source = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]), inventory = Path.GetFullPath(args[3]);
string[] permitted = ["scan-200.tif", "scan-1000.tif", "vector-1000.pdf", "mega-8.tif", "mega-8.pdf"];
if (!permitted.Any(name => source.Equals(Path.Combine(@"C:\Dev\corpus", name), StringComparison.OrdinalIgnoreCase)) ||
    !worker.Contains(@"\tiff\Native\", StringComparison.OrdinalIgnoreCase) || !File.Exists(worker) || Directory.Exists(output))
    throw new InvalidDataException("One explicit existing root corpus file, Native worker and unused output directory required.");
using var pinned = JsonDocument.Parse(File.ReadAllText(inventory));
var entry = pinned.RootElement.GetProperty("Files").EnumerateArray().Single(item =>
    item.GetProperty("RelativePath").GetString()!.Equals(Path.GetFileName(source), StringComparison.OrdinalIgnoreCase));
string expectedHash = entry.GetProperty("Sha256").GetString()!; long expectedBytes = entry.GetProperty("Bytes").GetInt64();
Directory.CreateDirectory(output);
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(180));
var token = deadline.Token; var watch = Stopwatch.StartNew(); var checks = new List<string>(); var stages = new List<object>();
var logger = new Diagnostics(); var samples = new OwnedMemory();
bool memoryBudgetExceeded = false;
using var sampleStop = new CancellationTokenSource();
Task sampling = Task.Run(async () => { while (!sampleStop.IsCancellationRequested) { samples.Sample(); if (samples.PeakWorking > 2048L * 1024 * 1024) { memoryBudgetExceeded = true; await deadline.CancelAsync(); } try { await Task.Delay(250, sampleStop.Token); } catch (OperationCanceledException) { } } });
Exception? failure = null; string? finalHash = null;
void Check(bool condition, string name) { if (!condition) throw new InvalidDataException(name); checks.Add(name); File.AppendAllText(Path.Combine(output,"progress.txt"), name + Environment.NewLine); }
string HashSource() { using var stream = File.OpenRead(source); return Convert.ToHexString(SHA256.HashData(stream)); }
EditingPage Page(IEditingArtifactLease lease, int index) => new(Guid.NewGuid(), lease.Id, index, lease.NativePages[index], new(0), lease.NativePages[index].Bounds);
DocumentEditingSnapshot Graph(IEditingArtifactLease lease) => new(0, [Page(lease, lease.NativePages.Length - 1)], lease.PreferredOutput, false, false, false, false);
async Task CancelObservedAsync(ProcessEditingArtifactProvider provider, Func<CancellationToken, Task<IEditingArtifactLease>> operation, string phase)
{
    using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
    logger.ClearRefusal();
    var before = OwnedMemory.ChildIds().ToHashSet();
    var pending = operation(cancel.Token); bool seen = false;
    for (int count = 0; count < 100 && !pending.IsCompleted; count++)
    {
        if (OwnedMemory.ChildIds().Any(id => !before.Contains(id))) { seen = true; break; }
        await Task.Delay(5, token);
    }
    bool finishedBeforeCancel = pending.IsCompleted;
    await cancel.CancelAsync(); var elapsed = Stopwatch.StartNew(); bool cancelled = false; string outcome;
    try { await using var completed = await pending; outcome = "FinishedBeforeCancellationObserved"; }
    catch (OperationCanceledException) when (cancel.IsCancellationRequested && !token.IsCancellationRequested) { cancelled = true; outcome = "Cancelled"; }
    catch (DocumentContentException) when (logger.OutputRefusal is "RasterPageBudget" or "RasterDocumentBudget" or "OutputCapacity") { outcome = "TypedBudgetRefusalBeforeCancellationCouldBeObserved"; }
    stages.Add(new { Phase = phase, OwnedWorkerObserved = seen, FinishedBeforeCancel = finishedBeforeCancel, CancellationObserved = cancelled, Outcome = outcome, DrainMs = elapsed.ElapsedMilliseconds });
    Check(elapsed.Elapsed < TimeSpan.FromSeconds(30), phase + ":DrainWithin30Seconds");
    if (cancelled) checks.Add(phase + ":CancellationObserved"); // Completion racing cancellation is recorded separately, never counted as cancellation.
}
try
{
    Check(new FileInfo(source).Length == expectedBytes && HashSource() == expectedHash, "PinnedOriginalBytesAndSha256");
    string work = Path.Combine(output, "work");
    await using (var provider = new ProcessEditingArtifactProvider(work, worker, new NoArchive(), logger, 1251))
    {
        using var registration = provider.RegisterImport(source);
        var started = Stopwatch.StartNew();
        await using var lease = await provider.OpenImportAsync(registration.Selection, token);
        Check(lease.Bytes == expectedBytes && lease.Sha256 == expectedHash && lease.NativePages.Length > 0, "ImmutablePrivateImportMatchesPinnedOriginal");
        using (var exclusive = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None))
            Check(exclusive.Length == expectedBytes, "OriginalSourceHandleReleasedAfterAdmission");
        stages.Add(new { Phase = "MetadataAdmission", Ms = started.ElapsedMilliseconds, lease.Bytes, Pages = lease.NativePages.Length,
            MaxWidth = lease.NativePages.Max(page => page.Width), MaxHeight = lease.NativePages.Max(page => page.Height),
            CoordinateSpaces = lease.NativePages.Select(page => page.Space.ToString()).Distinct().ToArray() });
        int count = lease.NativePages.Length;
        int[] selected = new[] { 0, count / 4, count / 2, count * 3 / 4, count - 1 }.Distinct().ToArray();
        foreach (int index in selected)
        {
            var page = Page(lease, index); var stage = Stopwatch.StartNew();
            var thumb = await provider.RenderThumbnailAsync(lease, page, 110, 110, token);
            Check(thumb.Width <= 110 && thumb.Height <= 110, "ThumbnailBounded:" + index);
            var frame = await provider.RenderAsync(lease, page, null, new(), 1024, 1024, token);
            Check(frame.Width <= 1024 && frame.Height <= 1024 && frame.Pixels.Length <= 1024 * 1024 * 4, "SparsePreviewBounded:" + index);
            stages.Add(new { Phase = "SparsePreview", Page = index, page.Geometry, ThumbnailWidth = thumb.Width, ThumbnailHeight = thumb.Height,
                frame.Width, frame.Height, PixelSha256 = Convert.ToHexString(SHA256.HashData(frame.Pixels)), Ms = stage.ElapsedMilliseconds });
        }
        var graph = Graph(lease); var preparation = Stopwatch.StartNew(); logger.ClearRefusal();
        try
        {
            await using var prepared = await provider.PrepareNativeOutputAsync(graph, [lease], token);
            Check(prepared.NativePages.Length == 1, "NativePreparationIncludesExactlyOneSelectedLastPage");
            stages.Add(new { Phase = "SelectedOnePagePreparation", Outcome = "Prepared", prepared.Bytes, prepared.Sha256, Ms = preparation.ElapsedMilliseconds });
        }
        catch (DocumentContentException) when (logger.OutputRefusal is "RasterPageBudget" or "RasterDocumentBudget" or "OutputCapacity")
        {
            stages.Add(new { Phase = "SelectedOnePagePreparation", Outcome = "TypedBudgetRefusal", logger.OutputRefusal, Ms = preparation.ElapsedMilliseconds });
            checks.Add("ExistingNativeOutputBudgetRefusalPreservedWithoutFallback");
        }
        await CancelObservedAsync(provider, ct => provider.PrepareNativeOutputAsync(graph, [lease], ct), "CancelSelectedOnePagePreparation");
    }
    await using (var cancelProvider = new ProcessEditingArtifactProvider(Path.Combine(output, "cancel-work"), worker, new NoArchive(), logger, 1251))
    {
        using var registration = cancelProvider.RegisterImport(source);
        await CancelObservedAsync(cancelProvider, ct => cancelProvider.OpenImportAsync(registration.Selection, ct), "CancelImportPreparation");
    }
    string[] privateFiles = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
        .Where(path => path.StartsWith(Path.Combine(output, "work") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(Path.Combine(output, "cancel-work") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToArray();
    string[] retainedContent = privateFiles.Where(path => !Path.GetFileName(path).StartsWith(".docview-", StringComparison.Ordinal)).ToArray();
    stages.Add(new { Phase = "Release", PrivateMarkerFiles = privateFiles.Length - retainedContent.Length, RetainedContentFiles = retainedContent.Length });
    Check(retainedContent.Length == 0, "AllOwnedPrivateSourceOutputAndPartialContentReleased");
    Check(OwnedMemory.ChildIds().Length == 0, "NoOwnedWorkerAfterProviderDisposal");
    finalHash = HashSource(); Check(finalHash == expectedHash && new FileInfo(source).Length == expectedBytes, "OriginalUnchangedAfterAllOperations");
}
catch (Exception error) { failure = error; }
finally
{
    await sampleStop.CancelAsync(); await sampling; samples.Sample();
    finalHash ??= HashSource();
    File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new
    {
        Passed = failure is null && !memoryBudgetExceeded, FailureType = failure?.GetType().Name, Failure = failure?.Message,
        DeadlineExceeded = deadline.IsCancellationRequested && !memoryBudgetExceeded, MemoryBudgetExceeded = memoryBudgetExceeded,
        Source = source, Bytes = expectedBytes, ExpectedHash = expectedHash, FinalHash = finalHash, Checks = checks, Stages = stages,
        ElapsedMs = watch.ElapsedMilliseconds, Memory = samples.Snapshot(), SqlCalled = false, ArchiveWrite = false,
        AllPagesRasterized = false, FullExport = false, MaximumPreviewBound = 1024, MaximumSelectedOutputPages = 1
    }, new JsonSerializerOptions { WriteIndented = true }));
}
return failure is null && !memoryBudgetExceeded ? 0 : 1;

sealed class NoArchive : IArchiveLocationProvider
{
    public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
        => throw new InvalidOperationException("Local corpus may never request archive/SQL access.");
}
sealed class Diagnostics : ILogger<ProcessEditingArtifactProvider>
{
    public string? OutputRefusal { get; private set; }
    public void ClearRefusal() => OutputRefusal = null;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (state is IEnumerable<KeyValuePair<string, object?>> values)
            foreach (var pair in values) if (pair.Key == "OutputRefusal") OutputRefusal = pair.Value?.ToString();
    }
}
sealed class OwnedMemory
{
    private long peakWorking, peakPrivate; private readonly HashSet<int> children = [];
    public long PeakWorking => peakWorking;
    public static List<Process> Children()
    {
        var result = new List<Process>();
        foreach (var process in Process.GetProcessesByName("DocView.Imaging.Worker"))
        {
            try { if (NtQueryInformationProcess(process.Handle, 0, out var info, Marshal.SizeOf<Basic>(), out _) == 0 && info.Parent.ToInt64() == Environment.ProcessId) { result.Add(process); continue; } }
            catch { }
            process.Dispose();
        }
        return result;
    }
    public static int[] ChildIds()
    {
        var processes = Children();
        try { return processes.Select(process => process.Id).ToArray(); }
        finally { foreach (var process in processes) process.Dispose(); }
    }
    public void Sample()
    {
        using var own = Process.GetCurrentProcess(); long working = own.WorkingSet64, committed = own.PrivateMemorySize64;
        foreach (var process in Children()) using (process) try { children.Add(process.Id); working += process.WorkingSet64; committed += process.PrivateMemorySize64; } catch { }
        peakWorking = Math.Max(peakWorking, working); peakPrivate = Math.Max(peakPrivate, committed);
    }
    public object Snapshot() => new { MaximumConcurrentOwnedWorkingSetBytes = peakWorking, MaximumConcurrentOwnedPrivateBytes = peakPrivate, ObservedWorkerIds = children.Order().ToArray(), SamplingMs = 250 };
    [StructLayout(LayoutKind.Sequential)] private struct Basic { public IntPtr Reserved, Peb, Reserved2, Reserved3, Pid, Parent; }
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int information, out Basic result, int length, out int returned);
}
