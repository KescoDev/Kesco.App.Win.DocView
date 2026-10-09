using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Tests;
using Microsoft.Extensions.Logging;

internal static class Program
{
    private static readonly List<string> checks = [];
    private static readonly List<object> cases = [];
    private static async Task<int> Main(string[] args)
    {
        string evidence = args[0], worker = args[1]; string? failure = null; int exit = 1;
        try
        {
            foreach (var scenario in new[] { ("bytes", 1, true, false), ("pages", 1025, false, false), ("compressed-info", 1, true, true) })
                await RunCase(evidence, worker, scenario.Item1, scenario.Item2, scenario.Item3, scenario.Item4);
            exit = 0;
        }
        catch (Exception error) { failure = error.GetType().Name; Console.Error.WriteLine(error is InvalidOperationException ? error.Message : failure); }
        finally
        {
            File.WriteAllText(Path.Combine(evidence, "pdf-mark.json"), JsonSerializer.Serialize(new
            { Success = exit == 0, FailureType = failure, Checks = checks, Cases = cases,
              ImagingSha256 = ArchivePdfMarkFixture.Hash(typeof(DocView.Imaging.ArchiveReleaseMetadataWriter).Assembly.Location), WorkerSha256 = ArchivePdfMarkFixture.Hash(worker) }, new JsonSerializerOptions { WriteIndented = true }));
        }
        return exit;
    }
    private static async Task RunCase(string evidence, string worker, string name, int count, bool large, bool compressed)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(100));
        string root = Path.Combine(evidence, name); Directory.CreateDirectory(root);
        var fixture = ArchivePdfMarkFixture.Create(Path.Combine(root, "original.pdf"), Path.Combine(root, "fixture-prepared.pdf"), count, large, compressed);
        string sourcePath = fixture.Plan.Sources[0].FilePath, work = Path.Combine(root, "work"), logs = Path.Combine(root, "logs");
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs, Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
        using var factory = DocViewLoggingComposition.CreateFactory(sink);
        await using var provider = new ProcessEditingArtifactProvider(work, worker, new NoArchiveReads(), factory.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
        using var registration = provider.RegisterImport(sourcePath);
        await using var source = await provider.OpenImportAsync(registration.Selection, deadline.Token);
        var pages = source.NativePages.Select((page, index) => new EditingPage(Guid.NewGuid(), source.Id, index, page, new(0), page.Bounds)).ToImmutableArray();
        var graph = new DocumentEditingState(pages, EditingOutputFormat.Pdf).Snapshot();
        await using var output = await provider.PrepareMarkedNativeOutputAsync(graph, [source], fixture.Plan.ReleaseMark!, deadline.Token);
        Require(output.NativePages.Length == count && output.NativePages.SequenceEqual(source.NativePages), name + ":AllNativeGeometryRetained");
        string physical = Directory.GetFiles(work, "*", SearchOption.AllDirectories).Single(file => new FileInfo(file).Length == output.Bytes && ArchivePdfMarkFixture.Hash(file) == output.Sha256);
        Require(ArchivePdfMarkFixture.Hash(physical, source.Bytes) == source.Sha256, name + ":AllSourceBytesIncludingFontsVectorsCustomInfoAnnotationsRetainedAsPrefix");
        // Independent PDFium inspection and every-page metadata read happen inside the real output worker before this receipt.
        Require(output.Bytes > fixture.Receipt.Bytes && output.Bytes - fixture.Receipt.Bytes < 4096, name + ":OnlyBoundedIncrementalMetadataAdded");
        var before = await provider.RenderAsync(source, pages[0], null, new(), 96, 96, deadline.Token);
        var outputPage = new EditingPage(Guid.NewGuid(), output.Id, 0, output.NativePages[0], new(0), output.NativePages[0].Bounds);
        var after = await provider.RenderAsync(output, outputPage, null, new(), 96, 96, deadline.Token);
        Require(before.Pixels.SequenceEqual(after.Pixels), name + ":ActualNativeRenderedAppearanceUnchanged");
        var sourceNotes = await provider.ReadAnnotationsAsync(source, pages[0], deadline.Token);
        var outputNotes = await provider.ReadAnnotationsAsync(output, outputPage, deadline.Token);
        Require(sourceNotes.Marks.Select(note => (note.Kind, note.Text, note.Bounds)).SequenceEqual(outputNotes.Marks.Select(note => (note.Kind, note.Text, note.Bounds))) && outputNotes.Marks.Any(note => note.Text == "preserved note"), name + ":ActualNativeAnnotationsReadbackUnchanged");
        Require(ArchivePdfMarkFixture.Hash(sourcePath) == fixture.Receipt.Sha256, name + ":OriginalUntouched");
        await output.DisposeAsync(); await source.DisposeAsync(); await provider.DisposeAsync(); await sink.DisposeAsync();
        Require(Directory.GetFiles(work, "*", SearchOption.AllDirectories).Length == 0, name + ":AllOwnedArtifactLeasesDrained");
        long peak = 0; bool nativeOutputSeen = false;
        foreach (string line in Directory.GetFiles(logs, "*.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadLines))
        {
            using var json = JsonDocument.Parse(line);
            if (!json.RootElement.TryGetProperty("Properties", out var properties) || !properties.TryGetProperty("Mode", out var mode) || mode.GetString() != "--prepare-output-stdio") continue;
            if (!properties.TryGetProperty("PeakCommittedBytes", out var memory)) continue;
            Require(properties.GetProperty("MetricsAvailable").GetBoolean(), name + ":ActualWorkerResourceMeasurementAvailable");
            peak = Math.Max(peak, memory.GetInt64()); nativeOutputSeen = true;
        }
        Require(nativeOutputSeen && peak is > 0 and <= 512L * 1024 * 1024, name + ":ActualWorkerPeakCommittedBelow512MiB");
        cases.Add(new { Name = name, InputBytes = fixture.Receipt.Bytes, OutputBytes = output.Bytes, Pages = count, PeakCommittedBytes = peak, WorkerJobLimitBytes = 512L * 1024 * 1024 });
    }
    private static void Require(bool value, string check) { if (!value) throw new InvalidOperationException(check); checks.Add(check); }
    private sealed class NoArchiveReads : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
            => throw new InvalidOperationException("ExplicitSyntheticImportCannotReadArchive");
    }
}
