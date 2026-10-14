using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

internal static class ArchiveCorpus60
{
    internal static async Task<int> Run(string[] args)
    {
        string corpus = Path.GetFullPath(args[0]), inventory = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        Directory.CreateDirectory(output);
        string root = Path.Combine(output, "archive-copy"); Directory.CreateDirectory(root);
        int? codePage = args.Length > 3 && int.Parse(args[3]) > 0 ? int.Parse(args[3]) : null;
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(output, "logs"),
            Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
        using var logs = DocViewLoggingComposition.CreateFactory(sink);
        string worker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        await using var renderer = new ProcessPageRenderer(worker, logs.CreateLogger<ProcessPageRenderer>(), codePage,
            mismatchOutbox: new FilePageCountMismatchOutbox(Path.Combine(output, "pending-mail")));
        var declared = new Dictionary<int, int>();
        if (args.Length > 4)
            foreach (string line in File.ReadLines(args[4]))
            {
                using var record = JsonDocument.Parse(line);
                if (record.RootElement.TryGetProperty("Properties", out var props) &&
                    props.TryGetProperty("Reason", out var reason) && reason.GetString() == "PageCountMismatch" &&
                    props.TryGetProperty("ImageId", out var id) && props.TryGetProperty("Expected", out var count))
                    declared[id.GetInt32()] = count.GetInt32();
            }
        using var json = JsonDocument.Parse(File.ReadAllText(inventory));
        var results = new List<object>();
        foreach (var file in json.RootElement.GetProperty("Files").EnumerateArray())
        {
            string name = file.GetProperty("File").GetString()!;
            int id = int.Parse(Path.GetFileNameWithoutExtension(name));
            string format = file.GetProperty("Format").GetString()!;
            int pages = file.GetProperty("Pages").GetInt32();
            if (pages == 0) continue;
            string source = Path.Combine(corpus, name), copy = ArchiveImagePath.Resolve(root, id, format);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!); File.Copy(source, copy, false);
            var image = new DocumentImage(id, 1, format, declared.GetValueOrDefault(id, pages), [root], 0, new FileInfo(source).Length);
            for (int page = 0; page < pages; page++)
            {
                string? error = null, hash = null, thumbnailError = null;
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                try { var frame = await renderer.RenderAsync(image, page, 1600, 1600, 0, limit.Token); hash = Convert.ToHexString(SHA256.HashData(frame.Pixels)); }
                catch (Exception failure) { error = failure.GetType().Name + ": " + failure.Message; }
                try { await renderer.RenderThumbnailAsync(image, page, 160, 160, 0, limit.Token); }
                catch (Exception failure) { thumbnailError = failure.GetType().Name + ": " + failure.Message; }
                results.Add(new { File = name, Page = page + 1, Error = error, ThumbnailError = thumbnailError, PixelSha256 = hash });
            }
            File.WriteAllText(Path.Combine(output, "archive.json"), JsonSerializer.Serialize(new { SourceCodePage = codePage,
                ActualArchiveRenderer = true, ActualSql = false, MetadataFromFileInspection = true, Results = results }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Archive renderer: {name}, {pages} pages");
        }
        return 0;
    }
}
