using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

// Real binary-stdio workers, independent hand-written TIFFs, finite owned cleanup. No database or UI mutations.
if (args.Length != 2) throw new ArgumentException("Pass backend label and full worker executable path.");
string backend = args[0], directory = Path.Combine(Path.GetTempPath(), "DocView-Incident48-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
int passed = 0;
try
{
    string plain = Path.Combine(directory, "plain.tif"), annotated = Path.Combine(directory, "unsupported-header.tif");
    WriteTiff(plain, false); WriteTiff(annotated, true);
    var originalHashes = new[] { plain, annotated }.Select(p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p)))).ToArray();
    long bytes = new FileInfo(plain).Length;
    await Check("control", new(plain, 0, 8, 8), null, null, null);
    await Check("byte mismatch", new(plain, 0, 8, 8, ExpectedBytes: bytes + 1), "IntegrityViolation", "ByteLengthMismatch", bytes);
    await Check("format mismatch", new(plain, 0, 8, 8, ExpectedFormat: "PDF"), "IntegrityViolation", "FormatMagicMismatch", null);
    await Check("page count mismatch", new(plain, 0, 8, 8, ExpectedPages: 2), "IntegrityViolation", "PageCountMismatch", 1);
    await Check("Wang header", new(annotated, 0, 8, 8, SourceCodePage: 1251), "UnsupportedContent", "EnvelopeRejected", 999);
    await Check("missing file", new(Path.Combine(directory, "absent.tif"), 0, 8, 8), "MissingFile", "SourceMissing", null);
    using (var locked = new FileStream(plain, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        await Check("sharing violation", new(plain, 0, 8, 8), "DecodeFailed", "SharingViolation", null, unchecked((int)0x80070020));
    var invalid = new PageFailureDiagnostic("SourceMetadata", "Mismatch") { Backend = "InjectedBackend" };
    try { invalid.Validate(); throw new Exception("Invalid backend accepted"); } catch (InvalidDataException) { passed++; }
    var cause = new IOException("private server and path must not enter logs", new InvalidOperationException("inner"));
    var preserve = typeof(DocumentStampReadDiagnostic).GetMethod("Preserve", BindingFlags.Static | BindingFlags.NonPublic)!;
    var wrapped = (Exception)preserve.Invoke(null, ["safe user message", cause, "Stamp.ComposePage"] )!;
    if (!ReferenceEquals(wrapped.Data[DocumentStampReadDiagnostic.PrimaryFailureKey], cause) || cause.InnerException is null)
        throw new Exception("Stamp primary exception lost");
    passed++;
    var stampLogger = new CaptureLogger<DocumentStampOverlayService>();
    var stampService = new DocumentStampOverlayService(null!, null!, stampLogger, null!, null!);
    var run = typeof(DocumentStampOverlayService).GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Instance)!.MakeGenericMethod(typeof(int));
    var stampTask = (Task<int>)run.Invoke(stampService, ["Stamp.ComposePage", new DocView.Domain.DocumentSignatureScope(
        new DocView.Domain.DocumentNodeContext(1), 1, 2), (Func<CancellationToken, Task<int>>)(_ => Task.FromException<int>(cause)), CancellationToken.None])!;
    try { await stampTask; throw new Exception("Stamp failure hidden"); }
    catch (DocumentContentException e)
    {
        if (!ReferenceEquals(e.Data[DocumentStampReadDiagnostic.PrimaryFailureKey], cause)) throw new Exception("Service discarded primary cause");
        if (stampLogger.Events.Count(e => e.Fields.ContainsKey("HResult")) != 2) throw new Exception("Inner chain not logged");
        if (stampLogger.Events.Any(e => e.Fields.Values.OfType<string>().Any(s => s.Contains("private server")))) throw new Exception("Raw stamp message leaked");
        passed++;
    }
    var logger = new CaptureLogger<ProcessPageRenderer>();
    var renderer = new ProcessPageRenderer(args[1], logger, 1251);
    try
    {
        var render = typeof(ProcessPageRenderer).GetMethod("RenderPrivateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var task = (Task<PageFrame>)render.Invoke(renderer, [new PageRequest(plain, 0, 8, 8, ExpectedBytes: bytes + 1,
            ExpectedFormat: "TIF", ExpectedPages: 1), CancellationToken.None])!;
        try { await task; throw new Exception("Parent accepted mismatched file"); }
        catch (Exception e) when (e.GetType().Name == "PrivatePageDecodeFailureException") { }
        var refusal = logger.Events.Single(e => e.Event == 2110).Fields;
        if (!Equals(refusal["Reason"], "ByteLengthMismatch") || !Equals(refusal["Actual"], bytes) ||
            !refusal.ContainsKey("CommandId") || !refusal.ContainsKey("CopyId") || !refusal.ContainsKey("WorkerId") ||
            !Equals(logger.Events.Single(e => e.Event == 2111).Fields["Backend"], backend))
            throw new Exception("Parent lost diagnostics or correlation");
        if (logger.Events.Any(e => e.Fields.Values.OfType<string>().Any(s => s.Contains(directory))))
            throw new Exception("Source path leaked into structured diagnostic");
        passed++;
    }
    finally { await renderer.DisposeAsync(); }
    if (!originalHashes.SequenceEqual(new[] { plain, annotated }.Select(p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p))))))
        throw new Exception("Source fixtures changed");
    passed++;
    Console.WriteLine($"PASS {backend}: {passed} checks");
}

finally { Directory.Delete(directory, true); }

async Task Check(string name, PageRequest request, string? error, string? reason, long? actual, int? hresult = null)
{
    var info = new ProcessStartInfo(Path.GetFullPath(args[1]), "--render-once-stdio")
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    using var worker = Process.Start(info) ?? throw new Exception("Worker start failed");
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    var stderr = worker.StandardError.ReadToEndAsync(deadline.Token);
    try
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(request), prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
        await worker.StandardInput.BaseStream.WriteAsync(prefix, deadline.Token);
        await worker.StandardInput.BaseStream.WriteAsync(json, deadline.Token);
        await worker.StandardInput.BaseStream.FlushAsync(deadline.Token);
        worker.StandardInput.Close();
        await worker.StandardOutput.BaseStream.ReadExactlyAsync(prefix, deadline.Token);
        int size = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (size is < 1 or > PageProtocol.MaxHeaderBytes) throw new Exception("Unbounded worker header");
        json = new byte[size]; await worker.StandardOutput.BaseStream.ReadExactlyAsync(json, deadline.Token);
        var reply = JsonSerializer.Deserialize<PageReply>(json)!;
        if (reply.Error != error) throw new Exception($"{name}: expected {error ?? "success"}, got {reply.Error}");
        if (error is null)
        {
            if (reply.Failure is not null || reply.ByteCount != 256) throw new Exception("Invalid success frame");
            byte[] pixels = new byte[reply.ByteCount]; await worker.StandardOutput.BaseStream.ReadExactlyAsync(pixels, deadline.Token);
            if (pixels.Any(p => p != 255)) throw new Exception("Control pixels changed");
        }
        else
        {
            var detail = reply.Failure ?? throw new Exception("Missing extended diagnostic"); detail.Validate();
            if (detail.Backend != backend || detail.Reason != reason || actual.HasValue && detail.Actual != actual ||
                hresult.HasValue && detail.HResult != hresult || reply.ByteCount != 0)
                throw new Exception($"{name}: wrong facts {JsonSerializer.Serialize(detail)}");
            if (name == "Wang header" && (detail.Feature != "UnsupportedHeader" || detail.CodePage != 1251))
                throw new Exception("Wang specific cause lost");
        }
        await worker.WaitForExitAsync(deadline.Token); await stderr;
        if (worker.ExitCode != (error is null ? 0 : 4)) throw new Exception("Wrong worker exit status");
        passed++; Console.WriteLine($"PASS {backend} {name}");
    }
    finally { if (!worker.HasExited) { worker.Kill(entireProcessTree: true); await worker.WaitForExitAsync(); } }
}

static void WriteTiff(string path, bool annotation)
{
    // Uncompressed 8x8 gray TIFF, one strip. Independent fixture, no selected codec used to write it.
    using var writer = new BinaryWriter(File.Create(path));
    writer.Write((byte)'I'); writer.Write((byte)'I'); writer.Write((ushort)42); writer.Write(8u);
    ushort count = (ushort)(annotation ? 10 : 9); writer.Write(count);
    uint payload = (uint)(8 + 2 + count * 12 + 4);
    Entry(256, 3, 1, 8); Entry(257, 3, 1, 8); Entry(258, 3, 1, 8); Entry(259, 3, 1, 1);
    Entry(262, 3, 1, 1); Entry(273, 4, 1, payload); Entry(277, 3, 1, 1); Entry(278, 4, 1, 8); Entry(279, 4, 1, 64);
    if (annotation) Entry(32932, 1, 8, payload + 64);
    writer.Write(0u); writer.Write(Enumerable.Repeat((byte)255, 64).ToArray());
    if (annotation) { writer.Write(999u); writer.Write(1u); }
    void Entry(ushort tag, ushort type, uint n, uint value) { writer.Write(tag); writer.Write(type); writer.Write(n); writer.Write(value); }
}
