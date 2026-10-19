using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Однократный процесс метаданных аннотаций выбранной страницы; срок, задание и отмена принадлежат родителю.</summary>
/// <remarks>Stdout contains framed bounded metadata only; source/text/tag contents are never diagnostics.
/// A partial stream never transfers ownership. Errors are fixed codes, and native stderr is suppressed.</remarks>
internal static class AnnotationInspectionHost
{
    /// <summary>Читает один закрытый запрос и завершается нулём только после полной проверки и выдачи Ready.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4];
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > SourcePreparationProtocol.MaximumRequestBytes) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            var request = JsonSerializer.Deserialize<AnnotationInspectionRequest>(json) ?? throw new InvalidDataException();
            AnnotationInspectionDecoder.Inspect(request, reply => Write(output, prefix, reply), new SkiaRasterPageDecoder()); return 0;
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
    /// <summary>Формирует пакет одной ограниченной записи; JSON всего документа, исходный DIB и изменяемое состояние не передаются.</summary>
    private static void Write(Stream output, byte[] prefix, AnnotationInspectionReply reply)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (json.Length is < 1 or > AnnotationInspectionProtocol.MaximumReplyBytes) throw new InvalidDataException("Oversized annotation frame.");
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Flush();
    }
}
