using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Закрытая однократная отрисовка черновика: ограниченные упорядоченные метаданные, конец ввода, рисование средствами формата, ограниченный пиксельный ответ и фактическое завершение.</summary>
/// <remarks>Parent owns job/deadline/cancellation. No source/native access precedes complete input; no partial
/// frame is published on error. Labels/text/fonts never appear in stdout diagnostics, stderr or error codes.</remarks>
internal static class AnnotationRenderHost
{
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput(); Console.SetError(TextWriter.Null);
        byte[] prefix = new byte[4];
        using var measurement = TiffDiagnostics.BeginRequest();
        try
        {
            var first = Read(input, prefix, "Begin", 0); var begin = first.Begin!; AnnotationRenderProtocol.Validate(begin);
            long characters = begin.CurrentGroup?.Length ?? 0;
            var groups = ImmutableArray.CreateBuilder<string>(begin.GroupCount);
            var removed = ImmutableArray.CreateBuilder<int>(begin.RemovedCount);
            var edits = ImmutableArray.CreateBuilder<NativeAnnotationEdit>(begin.EditCount);
            for (int index = 0; index < begin.GroupCount; index++)
            {
                string group = Read(input, prefix, "Group", index).Group!; AnnotationRenderProtocol.ValidateLabel(group);
                Charge(group.Length); groups.Add(group);
            }
            for (int index = 0; index < begin.RemovedCount; index++) removed.Add(Read(input, prefix, "Remove", index).Removed!.Value);
            for (int index = 0; index < begin.EditCount; index++)
            {
                var edit = Read(input, prefix, "Edit", index).Edit!; edit.Validate(); Charge(edit.Characters); edits.Add(edit);
            }
            _ = Read(input, prefix, "Finish", 0);
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing annotation preview input.");
            var plan = new AnnotationRenderPlan(begin.Request, begin.HasModifiedLayers, edits.MoveToImmutable(), removed.MoveToImmutable(),
                begin.Mode, begin.CurrentGroup, groups.MoveToImmutable());
            AnnotationRenderProtocol.Validate(plan);
            using var renderer = PreviewRenderingHost.Create();
            using var decoder = new PageDecoder(new SkiaAnnotationRasterizer(), new SkiaRasterPageDecoder(renderer), new SkiaPdfAnnotationAppearance(), renderer);
            var frame = decoder.Render(begin.Request, plan);
            Write(output, prefix, new(frame.PageCount, frame.Width, frame.Height, frame.Pixels.Length, null, frame.DecodeMilliseconds,
                StampView: frame.StampView, Acceleration: renderer.Outcome, TiffDiagnostics: measurement.Snapshot())
                { SourceGeometry = frame.SourceGeometry, Purpose = frame.Purpose, PdfDiagnostics = frame.PdfDiagnostics, HasMissingRasterBlocks = frame.HasMissingRasterBlocks });
            output.Write(frame.Pixels); output.Flush(); return 0;

            void Charge(int count)
            { if ((characters += count) > AnnotationInspectionProtocol.MaximumCharacters) throw new InvalidDataException("Annotation preview content budget exceeded."); }
        }
        catch (Exception error)
        {
            string code = error switch
            {
                FileNotFoundException or DirectoryNotFoundException => "MissingFile",
                UnauthorizedAccessException => "AccessDenied",
                FileMetadataMismatchException => "IntegrityViolation",
                UnsupportedDocumentFeaturesException or NotSupportedException => "UnsupportedContent",
                ArgumentOutOfRangeException => "PageRange",
                _ => "DecodeFailed"
            };
            var detail = error is UnsupportedDocumentFeaturesException feature ? feature.Diagnostic :
                error is FileMetadataMismatchException mismatch ? mismatch.Diagnostic : error.Data[PageFailureDiagnostic.ExceptionDataKey] as PageFailureDiagnostic;
            detail ??= new("PageDecode", code, error.GetType().Name.Split('`')[0]);
            detail = detail with { Backend = typeof(PageDecoder).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
                .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "DocViewTiffBackend")?.Value ?? "Unknown", HResult = error.HResult };
            try
            {
                TiffRequestDiagnostics? diagnostics = null;
                try { diagnostics = measurement.Snapshot(); } catch { }
                Write(output, prefix, new(0, 0, 0, 0, code, 0) { Failure = detail, TiffDiagnostics = diagnostics }); output.Flush();
            }
            catch { /* Закрытие родительского канала владеет отменой. */ }
            return 4;
        }
    }

    /// <summary>Проверяет длину пакета до выделения памяти, точный порядок, вариант и версию до удержания содержимого.</summary>
    private static AnnotationRenderInput Read(Stream input, byte[] prefix, string expected, int position)
    {
        input.ReadExactly(prefix); int count = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        int maximum = expected == "Edit" ? AnnotationRenderProtocol.MaximumEditBytes : AnnotationRenderProtocol.MaximumHeaderBytes;
        if (count < 1 || count > maximum) throw new InvalidDataException("Oversized annotation preview input.");
        byte[] bytes = new byte[count]; input.ReadExactly(bytes);
        var message = JsonSerializer.Deserialize<AnnotationRenderInput>(bytes) ?? throw new InvalidDataException();
        AnnotationRenderProtocol.Validate(message);
        if (message.Kind != expected || message.Position != position) throw new InvalidDataException("Out-of-order annotation preview input.");
        return message;
    }
    private static void Write(Stream output, byte[] prefix, PageReply reply)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (bytes.Length > PageProtocol.MaxHeaderBytes) throw new InvalidDataException("Oversized annotation preview response.");
        BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes);
    }
}
