using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocView.Imaging.Contracts;

if (args.Length != 3) return 2;
string backend = args[0], workerPath = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
Directory.CreateDirectory(output);
var checks = new List<object>();
try
{
    string malformed = Path.Combine(output, "invalid-wang.tif"), wang = Path.Combine(output, "visible-wang.tif"), pdf = Path.Combine(output, "visible-annotation.pdf");
    Fixtures.GrayTiff(malformed); Fixtures.VisibleWang(wang); Fixtures.Pdf(pdf);
    var hashes = new[] { malformed, wang, pdf }.Select(Hash).ToArray();
    var badFull = await Render(new(malformed, 0, 8, 8, SourceCodePage: 1251));
    Require(badFull.Reply.Failure?.Backend == backend && badFull.Reply.TiffDiagnostics?.Identity.Backend == backend, "worker compiled backend identity matches requested proof");
    Require(badFull.Reply.Error is not null && badFull.Reply.Failure?.WangBounds is { DescriptorBytes: -1 }, "full TIFF keeps invalid Wang bounds refusal");
    var badThumb = await Render(new(malformed, 0, 8, 8, Purpose: PageRenderPurpose.Thumbnail));
    Require(badThumb.Reply.Error is null && badThumb.Pixels[0] == 0 && badThumb.Pixels[4] == 255, "malformed separate Wang skipped; baked pixel retained");
    var full = await Render(new(wang, 0, 64, 96, SourceCodePage: 1251));
    var thumb = await Render(new(wang, 0, 64, 96, Purpose: PageRenderPurpose.Thumbnail));
    Require(full.Reply.Error is null && thumb.Reply.Error is null, "valid Wang both purposes render");
    Require(Pixel(full, 22, 28).SequenceEqual(new byte[] { 0, 0, 255, 255 }) && Pixel(thumb, 22, 28).SequenceEqual(new byte[] { 96, 96, 96, 255 }), "full has visible red Wang; thumbnail base gray");
    Require(Pixel(full, 2, 2).SequenceEqual(new byte[] { 0, 0, 0, 255 }) && Pixel(thumb, 2, 2).SequenceEqual(new byte[] { 0, 0, 0, 255 }), "baked TIFF control survives both modes");
    var pdfFull = await Render(new(pdf, 0, 100, 100));
    var pdfThumb = await Render(new(pdf, 0, 100, 100, Purpose: PageRenderPurpose.Thumbnail));
    Require(pdfFull.Reply.Error is null && pdfThumb.Reply.Error is null, "PDF both purposes render");
    Require(Pixel(pdfFull, 40, 60).SequenceEqual(new byte[] { 0, 0, 255, 255 }) && Pixel(pdfThumb, 40, 60).SequenceEqual(new byte[] { 255, 255, 255, 255 }), "PDF annotation rendered only full-view");
    Require(Pixel(pdfFull, 5, 95).SequenceEqual(new byte[] { 0, 0, 0, 255 }) && Pixel(pdfThumb, 5, 95).SequenceEqual(new byte[] { 0, 0, 0, 255 }), "PDF normal page content retained");
    using (var locked = new FileStream(malformed, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var refused = await Render(new(malformed, 0, 8, 8, Purpose: PageRenderPurpose.Thumbnail));
        Require(refused.Reply.Failure is { Reason: "SharingViolation", HResult: unchecked((int)0x80070020), SourceObjectKind: "File" }, "thumbnail still refuses sharing violation with actual object and OS code");
    }
    Require(hashes.SequenceEqual(new[] { malformed, wang, pdf }.Select(Hash)), "source hashes unchanged");
    Write(true, null); return 0;
}
catch (Exception error) { Write(false, error.ToString()); return 1; }

void Require(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); checks.Add(new { Name = name, Passed = true }); }
void Write(bool passed, string? failure) => File.WriteAllText(Path.Combine(output, "worker-proof.json"), JsonSerializer.Serialize(new
{
    Passed = passed, Failure = failure, Backend = backend, WorkerExeSha256 = Hash(workerPath), WorkerDllSha256 = Hash(Path.ChangeExtension(workerPath, ".dll")),
    RealWorkerIpc = true, Synthetic = true, Sql = false, Checks = checks
}, new JsonSerializerOptions { WriteIndented = true }));
static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
static byte[] Pixel((PageReply Reply, byte[] Pixels) rendered, int x, int y) => rendered.Pixels.AsSpan((y * rendered.Reply.Width + x) * 4, 4).ToArray();
async Task<(PageReply Reply, byte[] Pixels)> Render(PageRequest request)
{
    var info = new ProcessStartInfo(workerPath, "--render-once-stdio") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    using var worker = Process.Start(info) ?? throw new InvalidOperationException("Worker start failed");
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var stderr = worker.StandardError.ReadToEndAsync(deadline.Token);
    try
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(request), length = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(length, json.Length);
        await worker.StandardInput.BaseStream.WriteAsync(length, deadline.Token); await worker.StandardInput.BaseStream.WriteAsync(json, deadline.Token); worker.StandardInput.Close();
        await worker.StandardOutput.BaseStream.ReadExactlyAsync(length, deadline.Token);
        int count = BinaryPrimitives.ReadInt32LittleEndian(length); if (count is < 1 or > PageProtocol.MaxHeaderBytes) throw new InvalidDataException("Header budget");
        json = new byte[count]; await worker.StandardOutput.BaseStream.ReadExactlyAsync(json, deadline.Token);
        var reply = JsonSerializer.Deserialize<PageReply>(json) ?? throw new InvalidDataException("Reply missing");
        if (reply.ByteCount < 0 || reply.ByteCount > PageProtocol.MaxPixels * 4) throw new InvalidDataException("Pixel budget");
        byte[] pixels = new byte[reply.ByteCount]; await worker.StandardOutput.BaseStream.ReadExactlyAsync(pixels, deadline.Token);
        await worker.WaitForExitAsync(deadline.Token); await stderr;
        if (worker.ExitCode != (reply.Error is null ? 0 : 4)) throw new InvalidDataException("Exit code");
        if (reply.Error is null && reply.Purpose != request.Purpose) throw new InvalidDataException("Purpose acknowledgement missing");
        reply.Failure?.Validate();
        checks.Add(new { Purpose = request.Purpose.ToString(), reply.Error, reply.Failure, reply.TiffDiagnostics, PixelHash = Convert.ToHexString(SHA256.HashData(pixels)) });
        return (reply, pixels);
    }
    finally { if (!worker.HasExited) { worker.Kill(entireProcessTree: true); await worker.WaitForExitAsync(); } }
}

static class Fixtures
{
    internal static void GrayTiff(string path)
    {
        using var w = new BinaryWriter(File.Create(path)); w.Write((ushort)0x4949); w.Write((ushort)42); w.Write(8u); w.Write((ushort)10);
        void Tag(ushort id, ushort type, uint count, uint value) { w.Write(id); w.Write(type); w.Write(count); w.Write(value); }
        const uint offset = 8 + 2 + 10 * 12 + 4;
        Tag(256, 3, 1, 8); Tag(257, 3, 1, 8); Tag(258, 3, 1, 8); Tag(259, 3, 1, 1); Tag(262, 3, 1, 1);
        Tag(273, 4, 1, offset); Tag(277, 3, 1, 1); Tag(278, 4, 1, 8); Tag(279, 4, 1, 64); Tag(32932, 1, 16, offset + 64);
        w.Write(0u); byte[] pixels = Enumerable.Repeat((byte)255, 64).ToArray(); pixels[0] = 0; w.Write(pixels);
        w.Write(196612); w.Write(1); w.Write(2); w.Write(-1);
    }
    internal static void VisibleWang(string path)
    {
        byte[] tag = Wang(); const int n = 15, bits = 194, dx = 200, dy = 208, mark = 216; int pixels = (mark + tag.Length + 3) & ~3;
        using var file = File.Create(path); using var w = new BinaryWriter(file); w.Write((ushort)0x4949); w.Write((ushort)42); w.Write(8u); w.Write((ushort)n);
        void Tag(ushort t, ushort type, uint count, uint value) { w.Write(t); w.Write(type); w.Write(count); w.Write(value); }
        Tag(256, 4, 1, 64); Tag(257, 4, 1, 96); Tag(258, 3, 3, bits); Tag(259, 3, 1, 1); Tag(262, 3, 1, 2); Tag(273, 4, 1, (uint)pixels); Tag(274, 3, 1, 1); Tag(277, 3, 1, 3); Tag(278, 4, 1, 96); Tag(279, 4, 1, 64 * 96 * 3); Tag(282, 5, 1, dx); Tag(283, 5, 1, dy); Tag(284, 3, 1, 1); Tag(296, 3, 1, 2); Tag(32932, 1, (uint)tag.Length, mark); w.Write(0u);
        w.Write((ushort)8); w.Write((ushort)8); w.Write((ushort)8); w.Write(300u); w.Write(1u); w.Write(300u); w.Write(1u); w.Write(tag); while (file.Position < pixels) w.Write((byte)0);
        byte[] raster = Enumerable.Repeat((byte)96, 64 * 96 * 3).ToArray(); for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) Array.Clear(raster, (y * 64 + x) * 3, 3); w.Write(raster);
    }
    static byte[] Wang()
    {
        using var stream = new MemoryStream(); using var w = new BinaryWriter(stream, Encoding.ASCII, true); w.Write(196612); w.Write(1); w.Write(5); w.Write(164);
        byte[] attributes = new byte[164]; int[] fields = [1, 16, 20, 40, 52]; for (int i = 0; i < fields.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(i * 4), fields[i]); BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(112), 1700000000); BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(116), 1); w.Write(attributes);
        byte[] rotation = new byte[36]; int[] values = [1, 1000, 96, 96, 96, 96, 0, 0, 0x23456789]; for (int i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(rotation.AsSpan(i * 4), values[i]); Named("OiAnoDat", rotation);
        using var bitmap = new MemoryStream(); using (var p = new BinaryWriter(bitmap, Encoding.ASCII, true)) { p.Write(40); p.Write(4); p.Write(4); p.Write((ushort)1); p.Write((ushort)24); p.Write(0); p.Write(48); p.Write(3780); p.Write(3780); p.Write(0); p.Write(0); for (int y = 3; y >= 0; y--) for (int x = 0; x < 4; x++) p.Write((x < 2, y < 2) switch { (true, true) => new byte[] { 0, 0, 255 }, (false, true) => [0, 255, 0], (true, false) => [255, 255, 255], _ => [255, 0, 0] }); }
        Named("OiDIB", bitmap.ToArray()); Named("OiGroup", Encoding.ASCII.GetBytes("fixture-b\0")); Named("OiIndex", Encoding.ASCII.GetBytes("1\0")); return stream.ToArray();
        void Named(string name, byte[] payload) { w.Write(6); w.Write(12); var label = new byte[8]; Encoding.ASCII.GetBytes(name).CopyTo(label, 0); w.Write(label); w.Write(payload.Length); w.Write(payload); }
    }
    internal static void Pdf(string path)
    {
        string content = "0 0 0 rg 0 0 10 10 re f\n", appearance = "1 0 0 rg 0 0 30 30 re f\n";
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /Annots [5 0 R] >>", $"<< /Length {content.Length} >>\nstream\n{content}endstream", "<< /Type /Annot /Subtype /Square /Rect [30 30 60 60] /F 4 /AP << /N 6 0 R >> >>", $"<< /Type /XObject /Subtype /Form /BBox [0 0 30 30] /Resources << >> /Length {appearance.Length} >>\nstream\n{appearance}endstream"];
        using var stream = File.Create(path); void Write(string value) => stream.Write(Encoding.ASCII.GetBytes(value)); Write("%PDF-1.4\n"); var offsets = new List<long>();
        for (int i = 0; i < objects.Length; i++) { offsets.Add(stream.Position); Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        long xref = stream.Position; Write($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n"); foreach (long offset in offsets) Write($"{offset:D10} 00000 n \n"); Write($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
}
