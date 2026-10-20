using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Owns potentially blocking archive IO until admission completes or the parent terminates this private host.</summary>
internal static class SourceSnapshotHost
{
    internal static int Run()
    {
        Console.SetError(TextWriter.Null);
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        long readBytes = 0; int selected = -1;
        try
        {
            var request = Read<SourceSnapshotLoadRequest>(input);
            if (request.Paths.Length is < 1 or > 16 || request.ExpectedFormat is not ("TIF" or "TIFF" or "PDF") ||
                request.Paths.Any(path => string.IsNullOrWhiteSpace(path) || path.Length > 2048 || !Path.IsPathFullyQualified(path)))
                throw new InvalidDataException();
            FileStream? source = null;
            for (int index = 0; index < request.Paths.Length; index++)
            {
                try { source = new(request.Paths[index], FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan); selected = index; break; }
                catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { }
            }
            if (source is null) { Write(output, new SourceSnapshotLoadReply(-1, null, "MissingFile")); return 4; }
            PageFileStamp stamp;
            using (source)
            {
                stamp = new(source.Length, File.GetCreationTimeUtc(source.SafeFileHandle).Ticks, File.GetLastWriteTimeUtc(source.SafeFileHandle).Ticks);
                if (!stamp.IsValid) throw new InvalidDataException();
                Write(output, new SourceSnapshotLoadReply(selected, stamp, null));
                var reference = Read<SourceSnapshotReference>(input);
                using var destination = SourceSnapshotStream.OpenForAdmission(reference);
                if (reference.Bytes != stamp.Bytes || reference.Stamp != stamp) throw new InvalidDataException();
                byte[] buffer = new byte[65536]; long remaining = stamp.Bytes; bool first = true;
                while (remaining > 0)
                {
                    int count = source.ReadAtLeast(buffer.AsSpan(0, (int)Math.Min(buffer.Length, remaining)),
                        (int)Math.Min(1024, remaining), throwOnEndOfStream: false);
                    if (count == 0) throw new EndOfStreamException();
                    readBytes += count;
                    if (first)
                    {
                        first = false;
                        if (!NativeSourceFormat.Matches(request.ExpectedFormat == "TIFF" ? "TIF" : request.ExpectedFormat, buffer.AsSpan(0, count)))
                            throw new InvalidDataException();
                    }
                    destination.Write(buffer, 0, count); remaining -= count;
                }
                if (source.ReadByte() != -1 || source.Length != stamp.Bytes) throw new IOException();
            }
            // Ready pixels may only be requested after the archive file and writable view have both closed.
            Write(output, new SourceSnapshotLoadReply(selected, stamp, null, readBytes)); return 0;
        }
        catch (Exception error)
        {
            string code = error is UnauthorizedAccessException ? "AccessDenied" : error is InvalidDataException ? "InvalidSource" : "SourceReadFailed";
            try { Write(output, new SourceSnapshotLoadReply(selected, null, code, readBytes)); } catch { }
            return 4;
        }
    }
    private static T Read<T>(Stream input)
    {
        Span<byte> prefix = stackalloc byte[4]; input.ReadExactly(prefix);
        int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 1 or > PageProtocol.MaxHeaderBytes) throw new InvalidDataException();
        byte[] bytes = new byte[length]; input.ReadExactly(bytes);
        return JsonSerializer.Deserialize<T>(bytes) ?? throw new InvalidDataException();
    }
    private static void Write<T>(Stream output, T value)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value); Span<byte> prefix = stackalloc byte[4];
        if (bytes.Length > PageProtocol.MaxHeaderBytes) throw new InvalidDataException();
        BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes); output.Flush();
    }
}
