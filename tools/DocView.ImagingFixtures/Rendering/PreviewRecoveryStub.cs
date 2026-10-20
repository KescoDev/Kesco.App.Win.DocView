using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.ImagingFixtures;

/// <summary>Test-only read-only worker failure fixture, selected by reserved synthetic IDs 9901/9902.</summary>
internal static class PreviewRecoveryStub
{
    internal static int Run(PageRequest request)
    {
        bool cpu = Environment.GetEnvironmentVariable("DOCVIEW_RENDER_BACKEND") == "cpu";
        File.AppendAllText(request.FilePath + ".attempts", $"{Environment.ProcessId}:{(cpu ? "cpu" : "auto")}\n");
        if (!cpu || Path.GetFileNameWithoutExtension(request.FilePath) == "00009902") return 17;
        var output = Console.OpenStandardOutput();
        byte[] header = JsonSerializer.SerializeToUtf8Bytes(new PageReply(3, 1, 1, 4, null, 0, Acceleration: PreviewAccelerationOutcome.CpuDisabled)
            { SourceGeneration = request.Snapshot?.Generation ?? Guid.Empty });
        Span<byte> prefix = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, header.Length);
        output.Write(prefix); output.Write(header); output.Write(new byte[] { 19, 73, 151, 255 }); output.Flush();
        return 0;
    }
}
