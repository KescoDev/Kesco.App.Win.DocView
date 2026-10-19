using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Закрытый однократный процесс групп всего документа; stdout содержит ограниченные подписи, а не диагностическое содержимое.</summary>
internal static class AnnotationGroupHost
{
    /// <summary>Владеет каналами и выдаёт Ready только после полной проверки; родитель подтверждает фактический нулевой код выхода.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4];
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > AnnotationGroupProtocol.MaximumRequestBytes) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            var request = JsonSerializer.Deserialize<AnnotationGroupRequest>(json) ?? throw new InvalidDataException();
            if (input.ReadByte() != -1) throw new InvalidDataException();
            AnnotationGroupDecoder.Inspect(request, reply => Write(output, prefix, reply)); return 0;
        }
        catch (Exception error)
        {
            string code = error switch
            {
                FileNotFoundException or DirectoryNotFoundException => "MissingFile",
                UnauthorizedAccessException => "AccessDenied",
                FileMetadataMismatchException => "IntegrityViolation",
                UnsupportedDocumentFeaturesException or NotSupportedException => "UnsupportedContent",
                _ => "InspectionFailed"
            };
            try { Write(output, prefix, new("Error", 0, 0, Error: code)); } catch { /* Закрытие родительского канала управляет отменой. */ }
            return 4;
        }
    }
    private static void Write(Stream output, byte[] prefix, AnnotationGroupReply reply)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (json.Length is < 1 or > AnnotationGroupProtocol.MaximumReplyBytes) throw new InvalidDataException();
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Flush();
    }
}
