using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--compare", var beforeFile, var afterFile, var legacyFile, var metrics])
        {
            byte[] reference = ReadPng(legacyFile, out int width, out int height);
            double Error(string path)
            {
                var pixels = ReadPng(path, out int w, out int h);
                if (w != width || h != height) throw new InvalidDataException("Comparison geometry differs.");
                double sum = 0;
                for (int i = 0; i < pixels.Length; i++) if (i % 4 != 3) { double difference = pixels[i] - reference[i]; sum += difference * difference; }
                return Math.Sqrt(sum / (width * height * 3));
            }
            File.WriteAllText(metrics, JsonSerializer.Serialize(new { Width = width, Height = height, BeforeVsLegacyRmse = Error(beforeFile), AfterVsLegacyRmse = Error(afterFile) }));
            return;
        }
        string path = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]); Directory.CreateDirectory(output);
        using var renderer = new PageDecoder(rasterDecoder: new SkiaRasterPageDecoder());
        var first = renderer.Render(new(path, 0, 110, 110, Purpose: PageRenderPurpose.Thumbnail));
        var results = new List<object>();
        foreach (int size in new[] { 110, 220 })
        {
            foreach (int page in new[] { 0, 2, 10, 40, 99 }.Where(n => n < first.PageCount))
            {
                var times = new List<double>(); long allocated = 0; PageFrame? frame = null;
                for (int repeat = 0; repeat < 5; repeat++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
                    frame = renderer.Render(new(path, page, size, size, Purpose: PageRenderPurpose.Thumbnail));
                    times.Add(clock.Elapsed.TotalMilliseconds); allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                }
                Save(frame!, Path.Combine(output, $"page-{page}-{size}.png"));
                results.Add(new { Page = page, Size = size, Milliseconds = times, MedianMs = times.Order().ElementAt(2), AllocatedBytes = allocated / 5 });
            }
        }
        var sweep = Stopwatch.StartNew();
        for (int page = 0; page < Math.Min(100, first.PageCount); page++) _ = renderer.Render(new(path, page, 110, 110, Purpose: PageRenderPurpose.Thumbnail));
        double sweepMs = sweep.Elapsed.TotalMilliseconds;
        object? legacy = null;
        if (args.Contains("--legacy"))
        {
            try
            {
                byte[] source = File.ReadAllBytes(path); var times = new List<double>();
                for (int page = 0; page < Math.Min(100, first.PageCount); page++)
                {
                    var watch = Stopwatch.StartNew(); using var input = new MemoryStream(source);
                    var decoder = new TiffBitmapDecoder(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    using var bmp = new MemoryStream(); var encoder = new BmpBitmapEncoder(); encoder.Frames.Add(decoder.Frames[page]); encoder.Save(bmp); bmp.Position = 0;
                    using var original = new System.Drawing.Bitmap(bmp);
                    using var thumb = new System.Drawing.Bitmap(original, new System.Drawing.Size(first.Width, first.Height));
                    times.Add(watch.Elapsed.TotalMilliseconds);
                    if (page == 0) thumb.Save(Path.Combine(output, "legacy-0-110.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                legacy = new { Pages = times.Count, TotalMs = times.Sum(), MedianMs = times.Order().ElementAt(times.Count / 2) };
            }
            catch (Exception error) { legacy = new { Error = error.GetType().Name, error.Message }; }
        }
        using var sourceHash = File.OpenRead(path);
        File.WriteAllText(Path.Combine(output, "measurements.json"), JsonSerializer.Serialize(new { Backend = TiffDiagnostics.Identity().Backend,
            SourceHash = Convert.ToHexString(SHA256.HashData(sourceHash)), PageCount = first.PageCount, Results = results, SweepPages = Math.Min(100, first.PageCount), SweepMs = sweepMs, Legacy = legacy }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Pages={first.PageCount}; sweep={sweepMs:F1}ms; artifacts={output}");
    }
    private static void Save(PageFrame frame, string path)
    {
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var output = File.Create(path); png.Save(output);
    }
    private static byte[] ReadPng(string path, out int width, out int height)
    {
        using var input = File.OpenRead(path);
        var frame = new PngBitmapDecoder(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var bitmap = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        width = bitmap.PixelWidth; height = bitmap.PixelHeight;
        var pixels = new byte[width * height * 4]; bitmap.CopyPixels(pixels, width * 4, 0); return pixels;
    }
}
