using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

if (args.Length < 3) throw new ArgumentException("worker output-json corpus-directory...");
string worker = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);
Environment.SetEnvironmentVariable("DOCVIEW_RENDER_BACKEND", "cpu");
string owned = Path.Combine(Path.GetDirectoryName(output)!, "parity-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(owned, "0000"));
var results = new List<object>(); int checks = 0, pages = 0, warnings = 0, index = 0;
try
{
    foreach (string source in args.Skip(2).SelectMany(directory => Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".tif" or ".tiff" or ".pdf").Order(StringComparer.Ordinal))
    {
        index++; string format = Path.GetExtension(source).Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? "PDF" : "TIF";
        long bytes = new FileInfo(source).Length;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var original = File.OpenRead(source); byte[] before = SHA256.HashData(original); original.Close();
        await using var direct = new Direct(worker);
        var initial = await direct.Render(new(source, 0, 600, 800, ExpectedBytes: bytes, ExpectedFormat: format), deadline.Token);
        string fixture = ArchiveImagePath.Resolve(owned, 1, format);
        if (!Links.CreateHardLink(fixture, source, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
        var budget = new SourceSnapshotBudget(new());
        var image = new DocumentImage(1, 1, format, initial.PageCount, [owned], 0, bytes);
        await using (var snapshot = new ProcessPageRenderer(worker, NullLogger<ProcessPageRenderer>.Instance, sourceBudget: budget))
        {
            var admitted = await snapshot.RenderAsync(image, 0, 600, 800, 0, deadline.Token);
            Equal(initial, admitted); checks++;
            File.Delete(fixture); // Every later cold page/tag/thumbnail must use the snapshot.
            for (int page = 0; page < initial.PageCount; page++)
            {
                foreach (bool thumbnail in new[] { false, true })
                {
                    int width = thumbnail ? 110 : 600, height = thumbnail ? 110 : 800;
                    var purpose = thumbnail ? PageRenderPurpose.Thumbnail : PageRenderPurpose.Page;
                    var expected = await direct.Render(new(source, page, width, height, ExpectedBytes: bytes, ExpectedFormat: format,
                        ExpectedPages: initial.PageCount, Purpose: purpose), deadline.Token);
                    var actual = thumbnail ? await snapshot.RenderThumbnailAsync(image, page, width, height, 0, deadline.Token) :
                        await snapshot.RenderAsync(image, page, width, height, 0, deadline.Token);
                    Equal(expected, actual); checks++; if (!thumbnail && actual.HasMissingRasterBlocks) warnings++;
                }
                pages++;
            }
            if (budget.SourceOpenCount != 1 || budget.SourceReadBytes != bytes) throw new Exception("Repeated source IO.");
        }
        if (budget.ReservedBytes != 0 || budget.ActiveReaderProcessIds.Count != 0) throw new Exception("Source lifetime leak.");
        using var final = File.OpenRead(source);
        if (!before.AsSpan().SequenceEqual(SHA256.HashData(final))) throw new Exception("Source changed.");
        results.Add(new { Index = index, Format = format, Bytes = bytes, Pages = initial.PageCount, SourceOpens = budget.SourceOpenCount,
            SourceReadBytes = budget.SourceReadBytes, SourceBytesAfterClose = budget.ReservedBytes, OriginalUnchanged = true });
    }
    File.WriteAllText(output, JsonSerializer.Serialize(new { Files = index, Pages = pages, Checks = checks, RecoveredPages = warnings,
        PixelGeometryLayerParity = true, SourcesUnchanged = true, OriginalLinkRemovedAfterAdmission = true,
        SourceCacheFilesCreated = Directory.EnumerateFiles(owned, "*", SearchOption.AllDirectories).Count(), Results = results }, new JsonSerializerOptions { WriteIndented = true }));
}
finally
{
    string parent = Path.GetFullPath(Path.GetDirectoryName(output)!) + Path.DirectorySeparatorChar;
    if (!Path.GetFullPath(owned).StartsWith(parent, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Cleanup path escaped artifacts.");
    Directory.Delete(owned, recursive: true);
}
static void Equal(PageFrame expected, PageFrame actual)
{
    if (expected.PageCount != actual.PageCount || expected.Width != actual.Width || expected.Height != actual.Height ||
        !expected.Pixels.AsSpan().SequenceEqual(actual.Pixels) || expected.HasMissingRasterBlocks != actual.HasMissingRasterBlocks ||
        expected.Purpose != actual.Purpose || expected.SourceGeometry != actual.SourceGeometry || expected.StampView != actual.StampView)
        throw new Exception("Snapshot pixel/geometry/layer parity failed.");
}
static class Links
{
    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CreateHardLink(string link, string existing, IntPtr attributes);
}
sealed class Direct : IAsyncDisposable
{
    private readonly Process process;
    internal Direct(string executable)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        start.ArgumentList.Add("--stdio"); process = Process.Start(start)!;
    }
    internal async Task<PageFrame> Render(PageRequest request, CancellationToken token)
    {
        var input = process.StandardInput.BaseStream; var output = process.StandardOutput.BaseStream;
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(request), prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); await input.WriteAsync(prefix, token); await input.WriteAsync(bytes, token); await input.FlushAsync(token);
        await output.ReadExactlyAsync(prefix, token); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 1 or > PageProtocol.MaxHeaderBytes) throw new InvalidDataException();
        bytes = new byte[length]; await output.ReadExactlyAsync(bytes, token); var reply = JsonSerializer.Deserialize<PageReply>(bytes)!;
        if (reply.Error is not null || reply.ByteCount < 0 || reply.ByteCount > PageProtocol.MaxPixels * 4) throw new Exception("Direct source decoder refused: " + reply.Error);
        byte[] pixels = new byte[reply.ByteCount]; await output.ReadExactlyAsync(pixels, token);
        return new(reply.PageCount, reply.Width, reply.Height, pixels, reply.DecodeMilliseconds)
        { Purpose = reply.Purpose, SourceGeometry = reply.SourceGeometry, HasMissingRasterBlocks = reply.HasMissingRasterBlocks, StampView = reply.StampView };
    }
    public async ValueTask DisposeAsync()
    {
        if (!process.HasExited) process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); process.Dispose();
    }
}
