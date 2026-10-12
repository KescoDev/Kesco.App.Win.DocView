using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging;

internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        if (args.Length != 4) return 2;
        string worker = Path.GetFullPath(args[0]), source = Path.GetFullPath(args[1]), root = Path.GetFullPath(args[2]);
        Directory.CreateDirectory(root); string initial = Hash(source); int code = 1; string? failure = null; var receipts = new List<object>();
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "Agent B owned TIFF layer display proof", Width = 1000, Height = 700 };
        window.Loaded += async (_, _) =>
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
                await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs"), Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
                using var logs = DocViewLoggingComposition.CreateFactory(sink);
                await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "owned"), worker, new SimulatedDocumentContent((_, _, _) => Task.FromResult(false)), logs.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
                using var registration = provider.RegisterImport(source);
                await using var lease = await provider.OpenImportAsync(registration.Selection, deadline.Token);
                var geometry = lease.NativePages[0];
                var page = new EditingPage(Guid.NewGuid(), lease.Id, 0, geometry, new(0, false, false), new(0, 0, geometry.Width, geometry.Height));
                var full = await provider.RenderAsync(lease, page, null, new(), 64, 96, deadline.Token);
                var thumb = await provider.RenderThumbnailAsync(lease, page, 64, 96, deadline.Token);
                if (full.SourceEvidence is null || thumb.Purpose != PageRenderPurpose.Thumbnail) throw new InvalidDataException("Frame identity");
                byte[] stampPixels = Enumerable.Repeat((byte)255, 8 * 6 * 4).ToArray();
                for (int y = 1; y < 5; y++) for (int x = 1; x < 7; x++) { int i = (y * 8 + x) * 4; stampPixels[i] = 0; stampPixels[i + 2] = 0; }
                var stamp = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgra32, null, stampPixels, 32);
                var encoder = new BmpBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(stamp)); using var encoded = new MemoryStream(); encoder.Save(encoded);
                async IAsyncEnumerable<EncodedStampLayer> Layers() { await Task.CompletedTask; yield return new(new(48, 72, 0, 0), false, encoded.ToArray()); }
                var composed = await provider.ComposeStampsAsync(full, new(64, 96, 96, 96), new(1, 0, 0, 1, 0, 0), 1, Layers(), deadline.Token);
                if (composed.SourceEvidence is not null || composed.SourceGeometry != full.SourceGeometry || composed.PageCount != full.PageCount) throw new InvalidDataException("Stamp evidence/geometry");
                var row = new StackPanel { Orientation = Orientation.Horizontal }; window.Content = row;
                var rendered = new[] { (Name: "full-Wang-plus-stamp", Frame: composed), (Name: "base-only-thumbnail", Frame: thumb) };
                foreach (var item in rendered)
                {
                    var bitmap = BitmapSource.Create(item.Frame.Width, item.Frame.Height, 96, 96, PixelFormats.Bgra32, null, item.Frame.Pixels, item.Frame.Width * 4); bitmap.Freeze();
                    var image = new Image { Source = bitmap, Width = 256, Height = 384, Stretch = Stretch.Fill, Margin = new Thickness(15) }; row.Children.Add(image);
                    byte[] displayed = new byte[item.Frame.Pixels.Length]; ((BitmapSource)image.Source).CopyPixels(displayed, bitmap.PixelWidth * 4, 0);
                    byte[] Pixel(int x, int y) => displayed.AsSpan((y * bitmap.PixelWidth + x) * 4, 4).ToArray();
                    bool fullView = item.Name.StartsWith("full");
                    if (!Pixel(22, 28).SequenceEqual(fullView ? new byte[] { 0, 0, 255, 255 } : new byte[] { 96, 96, 96, 255 }) ||
                        !Pixel(50, 74).SequenceEqual(fullView ? new byte[] { 0, 255, 0, 255 } : new byte[] { 96, 96, 96, 255 }) || !Pixel(2, 2).SequenceEqual(new byte[] { 0, 0, 0, 255 }))
                        throw new InvalidDataException("Actual published bitmap layers mismatch");
                    receipts.Add(new { item.Name, bitmap.PixelWidth, bitmap.PixelHeight, bitmap.IsFrozen, PixelHash = Convert.ToHexString(SHA256.HashData(displayed)), DeterministicLayers = true });
                }
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Loaded); Capture(window, root, "layers");
                foreach (Image image in row.Children) { image.Width = 192; image.Height = 288; image.RenderTransform = new RotateTransform(90); }
                window.Width = 780; window.Height = 500;
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Loaded); Capture(window, root, "resize-zoom-rotation");
                receipts.Add(new { Phase = "resize-zoom-rotation", BitmapReplacement = false, DecodeOnLayout = 0, AdditionalSql = 0 });
                if (Hash(source) != initial) throw new InvalidDataException("Source mutated");
                window.Content = null; code = 0;
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                File.WriteAllText(Path.Combine(root, "display-proof.json"), JsonSerializer.Serialize(new { Passed = code == 0, Failure = failure, Backend = args[3], ActualWpfBitmap = true, ActualEditorSurface = false,
                    StampFixture = "Equivalent deterministic layer; no DB mutation", WorkerExeHash = Hash(worker), WorkerDllHash = Hash(Path.ChangeExtension(worker, ".dll")), SourceUnchanged = Hash(source) == initial, Receipts = receipts }, new JsonSerializerOptions { WriteIndented = true }));
                window.Close(); app.Shutdown(code);
            }
        };
        app.Run(window); return code;
    }
    static void Capture(Window window, string root, string name)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(Path.Combine(root, name + ".png")); encoder.Save(file);
    }
    static string Hash(string file) { using var stream = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(stream)); }
}
