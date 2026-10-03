using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>One-shot private stdio host for immutable working-copy preparation and bounded metadata batches.</summary>
/// <remarks>Owned by the parent artifact provider; no DB/UI access. Stdout contains framed JSON only.
/// Parent deadline/cancellation terminates this process and owns any resulting partial file cleanup.</remarks>
internal static class SourcePreparationHost
{
    /// <summary>Reads one bounded request and exits after Ready/Error; ordinary errors omit native messages and paths.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4];
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > SourcePreparationProtocol.MaximumRequestBytes) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            var request = JsonSerializer.Deserialize<SourcePreparationRequest>(json) ?? throw new InvalidDataException();
            using var decoder = new SourcePreparationDecoder(new SkiaRasterPageDecoder()); decoder.Prepare(request, reply => Write(output, prefix, reply)); return 0;
        }
        catch (Exception error)
        {
            string code = error switch
            {
                FileNotFoundException or DirectoryNotFoundException => "MissingFile",
                UnauthorizedAccessException => "AccessDenied",
                FileMetadataMismatchException => "IntegrityViolation",
                NotSupportedException => "Unsupported",
                _ => "PreparationFailed"
            };
            try { Write(output, prefix, new("Error", 0, 0, "", [], Error: code)); } catch { /* The owning pipe may already have closed. */ }
            return 4;
        }
    }
    /// <summary>Frames only bounded metadata; no whole document/raster buffer crosses the pipe.</summary>
    private static void Write(Stream output, byte[] prefix, SourcePreparationReply reply)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (json.Length is < 1 or > SourcePreparationProtocol.MaximumReplyBytes) throw new InvalidDataException("Metadata reply too large.");
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Flush();
    }
}
