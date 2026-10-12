using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

// Explicit read-only local corpus: no database writes, format conversion or source-file cleanup.
internal static class Program
{
    static async Task<int> Main(string[] args)
    {
        try { return await Run(args); }
        catch (Exception error) { Console.Error.WriteLine(error.GetType().Name + ": " + error.Message); return 1; }
    }
    static async Task<int> Run(string[] args)
    {
        string corpus = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(output);
        string worker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        var rows = new List<object>(); bool changed = false;
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(output, "logs"),
            Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(output, "owned"), worker,
            new SimulatedDocumentContent((_, _, _) => Task.FromResult(false)), logging.CreateLogger<ProcessEditingArtifactProvider>(),
            args.Length > 3 ? int.Parse(args[3]) : null);
        await CheckStamp(provider, output);
        foreach (string path in Directory.EnumerateFiles(corpus, args.Length > 4 ? args[4] : "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            string before = Hash(path), format = NativeSourceFormat.FromPath(path) ?? "Unsupported";
            int pages = 0, rendered = 0; string stage = "Admission", outcome = "UnsupportedFileType"; string? error = null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (format != "Unsupported")
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                    using var registration = provider.RegisterImport(path);
                    stage = "PrepareAndInspect";
                    await using var source = await provider.OpenImportAsync(registration.Selection, deadline.Token);
                    pages = source.NativePages.Length;
                    foreach (int index in Enumerable.Range(0, pages))
                    {
                        var geometry = source.NativePages[index];
                        var page = new EditingPage(Guid.NewGuid(), source.Id, index, geometry, new(0, false, false),
                            new(0, 0, geometry.Width, geometry.Height));
                        stage = "Annotations";
                        var annotations = await provider.ReadAnnotationsAsync(source, page, deadline.Token);
                        stage = "Render";
                        var frame = await provider.RenderAsync(source, page, null, new(), 1024, 1024, deadline.Token);
                        if (frame.Pixels.Length != frame.Width * frame.Height * 4 || frame.PageCount != pages)
                            throw new InvalidDataException("Invalid decoded frame.");
                        rendered++;
                    }
                    outcome = "Loaded"; stage = "Complete";
                }
            }
            catch (Exception failure) { outcome = "Refused"; error = failure.GetType().Name + ": " + failure.Message; }
            bool immutable = before == Hash(path); changed |= !immutable;
            rows.Add(new { File = Path.GetRelativePath(corpus, path), Format = format, Bytes = new FileInfo(path).Length,
                Sha256 = before, Pages = pages, RenderedPages = rendered, Outcome = outcome, Stage = stage,
                Error = error, SourceUnchanged = immutable, ElapsedMs = watch.ElapsedMilliseconds });
            File.WriteAllText(Path.Combine(output, "corpus.json"), JsonSerializer.Serialize(new { Backend = args[2],
                WorkerSha256 = Hash(worker), WorkerAssemblySha256 = Hash(Path.ChangeExtension(worker, ".dll")),
                SourceMutated = changed, Files = rows }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"{rows.Count}: {format} {outcome}, pages {rendered}/{pages}, {watch.ElapsedMilliseconds} ms");
        }
        using var table = JsonDocument.Parse(JsonSerializer.Serialize(rows));
        string[] columns = ["File", "Format", "Bytes", "Pages", "RenderedPages", "Outcome", "Stage", "Error", "SourceUnchanged", "ElapsedMs", "Sha256"];
        string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        File.WriteAllLines(Path.Combine(output, "corpus.csv"), new[] { string.Join(",", columns) }.Concat(
            table.RootElement.EnumerateArray().Select(row => string.Join(",", columns.Select(column => Csv(row.GetProperty(column).ToString()))))), System.Text.Encoding.UTF8);
        return changed ? 2 : 0;
    }
    static string Hash(string path) { using var input = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(input)); }
    static async Task CheckStamp(ProcessEditingArtifactProvider provider, string output)
    {
        byte[] pixels = Enumerable.Repeat((byte)255, 64 * 64 * 4).ToArray(), stampPixels = Enumerable.Repeat((byte)255, 8 * 6 * 4).ToArray();
        // Legacy makes the bottom-left RGB transparent; keep a white border around the red content.
        for (int y = 1; y < 5; y++) for (int x = 1; x < 7; x++) { int n = (y * 8 + x) * 4; stampPixels[n] = 0; stampPixels[n + 1] = 0; }
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(8, 6, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, stampPixels, 32);
        var encoder = new System.Windows.Media.Imaging.BmpBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var encoded = new MemoryStream(); encoder.Save(encoded);
        var evidence = new PageSourceEvidence(Guid.NewGuid(), new(100, DateTime.UtcNow.Ticks, DateTime.UtcNow.Ticks));
        var frame = new PageFrame(2, 64, 64, pixels, 1, evidence) { SourceGeometry = new(64, 64, "Pixels", 0, 0) };
        var result = await provider.ComposeStampsAsync(frame, new(64, 64, 96, 96), new(1, 0, 0, 1, 0, 0), 1, Layers(), CancellationToken.None);
        int location = (22 * 64 + 22) * 4;
        bool passed = result.SourceEvidence is null && frame.SourceEvidence == evidence && result.PageCount == 2 &&
            result.SourceGeometry == frame.SourceGeometry && pixels.All(value => value == 255) &&
            result.Pixels[location] == 0 && result.Pixels[location + 1] == 0 && result.Pixels[location + 2] == 255 && result.Pixels[0] == 255;
        File.WriteAllText(Path.Combine(output, "stamp-composition.json"), JsonSerializer.Serialize(new { Passed = passed,
            InputEvidencePresent = frame.SourceEvidence is not null, OutputEvidencePresent = result.SourceEvidence is not null,
            ActualWorker = true, LayerCount = 1, DeterministicOverlayPixel = passed, BaseUnchanged = pixels.All(value => value == 255),
            Sample = result.Pixels.Skip(location).Take(4).Select(value => (int)value).ToArray(), FirstColoredPixel = Enumerable.Range(0, 64 * 64).FirstOrDefault(n => result.Pixels[n * 4] != 255, -1) }));
        if (!passed) throw new InvalidDataException("Stamp composition regression failed.");
        async IAsyncEnumerable<EncodedStampLayer> Layers() { await Task.CompletedTask; yield return new(new(20, 20, 0, 0), false, encoded.ToArray()); }
    }
}
