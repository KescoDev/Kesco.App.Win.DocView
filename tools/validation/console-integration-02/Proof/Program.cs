using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.ImagingFixtures;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args) => args.Length == 4 && args[0] == "Thumbnails"
        ? ThumbnailGui(args[1]) : RunAsync(args).GetAwaiter().GetResult();
    private static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 4 && args[0] == "Sql") return await SqlAsync(args[1]);
        if (args.Length == 4 && args[0] == "Console") return await ConsoleAsync(args);
        if (args.Length == 4 && args[0] == "Filters") return await FiltersAsync(args);
        if (args.Length == 3 && args[0] == "FilterObserver") return await FilterObserverAsync(args);
        if (args.Length != 4 || args[0] != "Worker") return 2;
        string root = Path.GetFullPath(args[1]), executable = Path.GetFullPath(args[2]);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var checks = new List<string>(); string? failure = null;
        try
        {
            if (Hash(executable) != args[3] || !root.StartsWith(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("WorkerOrPrivateRootPinMismatch");
            foreach (bool pdf in new[] { false, true })
            {
                string sourcePath = Path.Combine(root, pdf ? "source.pdf" : "source.tif");
                if (pdf) FixtureCorpus.WritePdf(sourcePath); else FixtureCorpus.WriteTiff(sourcePath, 64, 96, 2);
                string original = Hash(sourcePath);
                await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, pdf ? "pdf-work" : "tiff-work"),
                    executable, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
                using var choice = provider.RegisterImport(sourcePath);
                await using var source = await provider.OpenImportAsync(choice.Selection, deadline.Token);
                int expectedPages = pdf ? 3 : 2;
                if (source.NativePages.Length != expectedPages) throw new InvalidOperationException("WorkerInspectionPageCount");
                checks.Add((pdf ? "Pdf" : "Tiff") + "ShippedWorkerImportAndInspect");
                var geometry = source.NativePages[1];
                var page = new EditingPage(Guid.NewGuid(), source.Id, 1, geometry, new(0), geometry.Bounds);
                foreach (int pixels in new[] { 96, 768 })
                {
                    var frame = await provider.RenderAsync(source, page, null, new(), pixels, pixels, deadline.Token);
                    if (frame.PageCount != expectedPages || frame.Width < 1 || frame.Height < 1 || frame.Pixels.Length != frame.Width * frame.Height * 4)
                        throw new InvalidOperationException("WorkerRenderFrame");
                    checks.Add((pdf ? "Pdf" : "Tiff") + "ShippedWorkerRender" + pixels);
                }
                var rotated = page with { Transform = new(1) };
                var state = new DocumentEditingState([rotated], EditingOutputFormat.Tiff);
                await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], deadline.Token);
                if (output.NativePages.Length != 1 || Hash(sourcePath) != original) throw new InvalidOperationException("WorkerPreparationOrSourceChanged");
                checks.Add((pdf ? "Pdf" : "Tiff") + "ShippedWorkerNativePreparationPreservesSource");
                await output.DisposeAsync(); await source.DisposeAsync(); await provider.DisposeAsync();
                if (Directory.GetFiles(Path.Combine(root, pdf ? "pdf-work" : "tiff-work"), "*", SearchOption.AllDirectories).Length != 0)
                    throw new InvalidOperationException("WorkerOwnedArtifactsNotDrained");
                checks.Add((pdf ? "Pdf" : "Tiff") + "ShippedWorkerOwnedArtifactDrain");
            }
        }
        catch (Exception error) { failure = error.GetType().Name + ": " + error.Message; }
        File.WriteAllText(Path.Combine(root, "shipped-worker.json"), JsonSerializer.Serialize(new
        {
            Success = failure is null, Failure = failure, Checks = checks, ActualWpfWorkerAssets = true,
            WorkerSha256 = Hash(executable),
            ManagedWorkerSha256 = File.Exists(Path.ChangeExtension(executable, ".dll")) ? Hash(Path.ChangeExtension(executable, ".dll")) : null,
            ManagedWorkerBundled = !File.Exists(Path.ChangeExtension(executable, ".dll")),
            InfrastructureSha256 = Hash(typeof(ProcessEditingArtifactProvider).Assembly.Location),
            ApplicationSha256 = Hash(typeof(DocumentEditingState).Assembly.Location), NoSql = true,
            OriginalSourcePreserved = failure is null
        }, new JsonSerializerOptions { WriteIndented = true }));
        return failure is null ? 0 : 1;
    }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private sealed class NoArchive : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext origin, int document, int image, CancellationToken token) =>
            throw new InvalidOperationException("No archive access in worker probe.");
    }
}
