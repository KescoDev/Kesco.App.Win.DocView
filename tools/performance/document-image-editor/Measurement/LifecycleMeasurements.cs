using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;

namespace DocView.EditorPerf.Measurement;

/// <summary>Finite repeated private preparation, deterministic fidelity reference and controlled owned-worker failure/restart.</summary>
internal static class LifecycleMeasurements
{
    internal static async Task RunAsync(string root, string worker)
    {
        using var journal = new Journal(root, "lifecycle");
        var items = JsonSerializer.Deserialize<Corpus.Item[]>(await File.ReadAllTextAsync(Path.Combine(root, "corpus.json")))!;
        foreach (var item in items.Where(item => item.Width != 0))
        {
            string path = Path.Combine(root, "corpus", item.Name);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                await using var provider = NativeMeasurements.Provider(root, worker, journal);
                await journal.MeasureAsync(item.Name, "editor-copy-inspect-open-repetition", repeat, async () =>
                {
                    using var choice = provider.RegisterImport(path); await using var source = await provider.OpenImportAsync(choice.Selection, default);
                    if (source.NativePages.Length != item.Pages || source.Sha256 != item.Sha256) throw new InvalidDataException();
                    if (item.Name == "small/color.tif")
                    {
                        var frame = await provider.RenderAsync(source, NativeMeasurements.Page(source), null, new(), 1200, 1600, default);
                        // Independent Windows WIC TIFF decode, not a second call into the same baseline codec.
                        using var original = File.OpenRead(path); var decoder = new TiffBitmapDecoder(original, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        var converted = new FormatConvertedBitmap(decoder.Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                        byte[] pixels = new byte[1200 * 1600 * 4]; converted.CopyPixels(pixels, 1200 * 4, 0);
                        if (!frame.Pixels.AsSpan().SequenceEqual(pixels)) throw new InvalidDataException("Independent fidelity mismatch.");
                        journal.Evidence(new { Corpus = item.Name, Scenario = "independent-WIC-native-grid-fidelity", Equal = true, Sha256 = Convert.ToHexString(SHA256.HashData(pixels)), Dpi = source.NativePages[0].DpiX });
                    }
                    return null;
                });
                journal.Evidence(new { Corpus = item.Name, Scenario = "post-close-resources", Iteration = repeat,
                    ManagedRetainedBytes = GC.GetTotalMemory(true), Handles = Process.GetCurrentProcess().HandleCount,
                    RemainingPrivateFiles = Directory.GetFiles(Path.Combine(root, "native-work"), "*", SearchOption.AllDirectories).Length });
            }
            if (await Corpus.HashAsync(path) != item.Sha256) throw new InvalidDataException("Source changed.");
        }
        string archive = Path.Combine(root, "failure-archive"), named = ArchiveImagePath.Resolve(archive, 500, "TIF");
        Directory.CreateDirectory(Path.GetDirectoryName(named)!); File.Copy(Path.Combine(root, "corpus", "scan-200.tif"), named);
        var logger = new ProbeLogger<ProcessPageRenderer>(journal);
        await using (var viewer = new ProcessPageRenderer(worker, logger))
        {
            var image = new DocumentImage(500, 1, "TIF", 200, [archive], 0);
            await viewer.RenderAsync(image, 0, 1600, 1600, 0, default);
            using var retainedWorker = Process.GetProcessById(logger.ProcessId); _ = retainedWorker.Handle;
            int pid = retainedWorker.Id;
            logger.Flushed = () => retainedWorker.Kill();
            await journal.MeasureAsync("scan-200.tif", "controlled-owned-worker-exit-after-flush", 0,
                async () => await viewer.RenderAsync(image, 199, 1600, 1600, 0, default), true);
            logger.Flushed = null;
            if (!retainedWorker.HasExited) throw new InvalidOperationException();
            await journal.MeasureAsync("scan-200.tif", "worker-failure-restart", 0,
                async () => await viewer.RenderAsync(image, 199, 1600, 1600, 0, default));
            if (logger.ProcessId == pid) throw new InvalidOperationException();
        }
        File.Delete(named);
        journal.Evidence(new { Scenario = "lifecycle-final-cleanup", RemainingPrivateFiles = Directory.GetFiles(Path.Combine(root, "native-work"), "*", SearchOption.AllDirectories).Length });
    }
}
