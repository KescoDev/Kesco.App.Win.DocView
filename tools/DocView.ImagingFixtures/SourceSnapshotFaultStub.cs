using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.ImagingFixtures;

/// <summary>Deterministic admission faults; never referenced by the product worker or production composition.</summary>
internal static class SourceSnapshotFaultStub
{
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        var request = Read<SourceSnapshotLoadRequest>(input); string path = request.Paths[0];
        string mode = Path.GetFileNameWithoutExtension(path);
        if (mode == "00009907")
        {
            using var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var stamp = new PageFileStamp(source.Length, File.GetCreationTimeUtc(source.SafeFileHandle).Ticks, File.GetLastWriteTimeUtc(source.SafeFileHandle).Ticks);
            Write(output, new SourceSnapshotLoadReply(0, stamp, null));
            using var destination = SourceSnapshotStream.OpenForAdmission(Read<SourceSnapshotReference>(input));
            File.WriteAllText(path + ".admission.started", Environment.ProcessId.ToString());
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!File.Exists(path + ".admission.release"))
            { if (watch.Elapsed > TimeSpan.FromSeconds(8)) return 4; Thread.Sleep(10); }
            source.CopyTo(destination); Write(output, new SourceSnapshotLoadReply(0, stamp, null, source.Length)); return 0;
        }
        if (mode is "00009903" or "00009904" or "00009905")
        {
            var info = new FileInfo(path); var stamp = new PageFileStamp(info.Length, info.CreationTimeUtc.Ticks, info.LastWriteTimeUtc.Ticks);
            Write(output, new SourceSnapshotLoadReply(0, stamp, null));
            using var destination = SourceSnapshotStream.OpenForAdmission(Read<SourceSnapshotReference>(input));
            destination.Write("%PDF-"u8);
            if (mode == "00009903") { Write(output, new SourceSnapshotLoadReply(0, null, "SourceReadFailed", 5)); return 4; }
            if (mode == "00009904") return 4; // Abrupt EOF after a partial write, without publication acknowledgement.
        }
        File.WriteAllText(path + ".admission.started", Environment.ProcessId.ToString());
        return input.ReadByte(); // Parent waits for a reply and must terminate this owned host.
    }
    private static T Read<T>(Stream input)
    {
        byte[] prefix = new byte[4]; input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 1 or > PageProtocol.MaxHeaderBytes) throw new InvalidDataException();
        byte[] json = new byte[length]; input.ReadExactly(json); return JsonSerializer.Deserialize<T>(json)!;
    }
    private static void Write<T>(Stream output, T value)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(value), prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Flush();
    }
}
