using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.ImagingFixtures;

/// <summary>Finite stdio fixture for partial background replies and cancellation, selected only by synthetic image9920.</summary>
internal static class BackgroundDrainStub
{
    internal static void Run(PageRequest request)
    {
        using var snapshot = request.Snapshot is { } reference ? SourceSnapshotStream.Open(reference) : null;
        string mode = Environment.GetEnvironmentVariable("DOCVIEW_FIXTURE_DRAIN_MODE") ?? "prefix";
        string path = request.FilePath;
        File.AppendAllText(path + ".attempts", Environment.ProcessId + "\n");
        var reply = new PageReply(3, 1, 1, 4, null, 0, SourceStamp: request.Snapshot?.Stamp)
        { SourceGeneration = request.Snapshot?.Generation ?? Guid.Empty, Purpose = request.Purpose };
        if (request.PageIndex == 0 && mode == "invalid") reply = reply with { ByteCount = 8 };
        if (request.PageIndex == 0 && mode == "generation") reply = reply with { SourceGeneration = Guid.NewGuid() };
        if (request.PageIndex == 0 && mode == "error") reply = reply with
        {
            Error = "IntegrityViolation", PageCount = 0, Width = 0, Height = 0, ByteCount = 0, SourceStamp = null,
            Failure = new("SourceMetadata", "PageCountMismatch", Expected: 3, Actual: 4)
        };
        byte[] header = JsonSerializer.SerializeToUtf8Bytes(reply);
        byte[] prefix = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, header.Length);
        byte[] pixels = reply.Error is null ? [19, 73, 151, 255] : [];
        var output = Console.OpenStandardOutput();
        if (request.PageIndex != 0)
        {
            output.Write(prefix); output.Write(header); output.Write(pixels); output.Flush(); return;
        }
        int prefixPart = mode is "pixels" or "hang-pixels" ? 4 : 2;
        output.Write(prefix, 0, prefixPart);
        if (prefixPart == 4) { output.Write(header); output.Write(pixels, 0, 2); }
        output.Flush();
        File.WriteAllText(path + ".started", Environment.ProcessId.ToString());
        var timer = Stopwatch.StartNew();
        while (mode.StartsWith("hang", StringComparison.Ordinal) || !File.Exists(path + ".release"))
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(12)) throw new TimeoutException("Owned background fixture deadline.");
            Thread.Sleep(1);
        }
        if (prefixPart == 4) output.Write(pixels, 2, 2);
        else { output.Write(prefix, 2, 2); output.Write(header); output.Write(pixels); }
        output.Flush();
        File.WriteAllText(path + ".finished", Environment.ProcessId.ToString());
    }
}
