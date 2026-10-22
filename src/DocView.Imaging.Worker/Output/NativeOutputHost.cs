using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>One-shot private PDF/TIFF output host; full input and closed-output reopen precede metadata publication.</summary>
/// <remarks>Parent owns job/deadline/source leases and every registered partial output. This host has no UI/DB
/// access or file-publication authority. Native error text, paths/hash/content never enter logs/stdout errors.
/// A responsive native stall is still terminated by the external parent; no UI message loop or hidden timer.</remarks>
internal static class NativeOutputHost
{
    /// <summary>Reads bounded ordered input through Finish/EOF and emits native metadata/Ready or one safe terminal error.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4];
        using var measurement = TiffDiagnostics.BeginRequest();
        try
        {
            var first = Read(input, prefix);
            if (first.Kind != "Begin") throw new InvalidDataException("Missing native output header.");
            var begin = first.Begin!; NativeOutputProtocol.Validate(begin);
            var sources = ImmutableArray.CreateBuilder<NativeOutputSource>(begin.SourceCount);
            for (int index = 0; index < begin.SourceCount; index++)
            {
                var frame = Read(input, prefix);
                if (frame.Kind != "Source" || frame.Position != index) throw new InvalidDataException("Invalid native source ordering.");
                sources.Add(frame.Source!);
            }
            var pages = ImmutableArray.CreateBuilder<NativeOutputPage>(begin.PageCount);
            long removedOrdinals = 0;
            while (pages.Count < begin.PageCount)
            {
                var frame = Read(input, prefix);
                if (frame.Kind != "Pages" || frame.Position != pages.Count || frame.Pages!.Length > begin.PageCount - pages.Count)
                    throw new InvalidDataException("Invalid native output page ordering.");
                foreach (var page in frame.Pages)
                {
                    if (page is null) throw new InvalidDataException("Missing native output page.");
                    removedOrdinals += page.RemovedOrdinals.IsDefault ? 0 : page.RemovedOrdinals.Length;
                    if (removedOrdinals > NativeOutputProtocol.MaximumRemovedOrdinals) throw new UnsupportedDocumentFeaturesException();
                }
                pages.AddRange(frame.Pages);
            }
            long characters = 0; int lastPosition = -1;
            var edits = new Dictionary<int, List<NativeAnnotationEdit>>();
            for (int index = 0; index < begin.AnnotationCount; index++)
            {
                var frame = Read(input, prefix);
                if (frame.Kind != "Annotation" || frame.Position < lastPosition || frame.Position >= pages.Count)
                    throw new InvalidDataException("Invalid annotation output ordering.");
                lastPosition = frame.Position;
                var page = pages[frame.Position];
                if (!page.HasModifiedLayers || page.Annotations == NativeAnnotationOutput.Remove ||
                    (characters += frame.Annotation!.Characters) > AnnotationInspectionProtocol.MaximumCharacters)
                    throw new InvalidDataException("Invalid annotation output policy/content budget.");
                if (!edits.TryGetValue(frame.Position, out var batch)) edits.Add(frame.Position, batch = []);
                if (batch.Count >= AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
                batch.Add(frame.Annotation);
            }
            long overlayBytes = 0; int overlayStamps = 0, lastOverlayPosition = -1;
            for (int index = 0; index < begin.OverlayPageCount; index++)
            {
                var frame = Read(input, prefix);
                if (frame.Kind != "Overlay" || frame.Position <= lastOverlayPosition || frame.Position >= pages.Count)
                    throw new InvalidDataException("Invalid native overlay page ordering.");
                lastOverlayPosition = frame.Position; var header = frame.Overlay!;
                if (header.StampCount > begin.OverlayStampCount - overlayStamps)
                    throw new InvalidDataException("External stamp count exceeds declaration.");
                var stamps = ImmutableArray.CreateBuilder<EncodedStampLayer>(header.StampCount);
                for (int stamp = 0; stamp < header.StampCount; stamp++)
                {
                    var layer = Read(input, prefix);
                    if (layer.Kind != "Stamp" || layer.Position != frame.Position || layer.Stamp!.EncodedBytes > begin.OverlayEncodedBytes - overlayBytes)
                        throw new InvalidDataException("Invalid external stamp payload declaration.");
                    var metadata = layer.Stamp; overlayBytes += metadata.EncodedBytes; overlayStamps++;
                    if (overlayBytes > NativeOutputProtocol.MaximumOverlayEncodedBytes || overlayStamps > NativeOutputProtocol.MaximumOverlayStamps)
                        throw new InvalidDataException("External overlay budget exceeded.");
                    byte[] encoded = new byte[metadata.EncodedBytes]; input.ReadExactly(encoded);
                    stamps.Add(new(metadata.Placement, metadata.InternalMark, encoded));
                }
                pages[frame.Position] = pages[frame.Position] with
                { ExternalOverlays = new(header.Page, stamps.MoveToImmutable(), header.IsAnnulled) };
            }
            if (overlayBytes != begin.OverlayEncodedBytes || overlayStamps != begin.OverlayStampCount)
                throw new InvalidDataException("Incomplete external overlay payloads.");
            var last = Read(input, prefix);
            if (last.Kind != "Finish" || last.Position != begin.PageCount || input.ReadByte() != -1)
                throw new InvalidDataException("Incomplete native output input.");
            foreach (var pair in edits) pages[pair.Key] = pages[pair.Key] with { Edits = pair.Value.ToImmutableArray() };
            var plan = new NativeOutputPlan(sources.MoveToImmutable(), pages.MoveToImmutable(), begin.OutputPath, begin.MaximumBytes, begin.Format,
                begin.SourceCodePage, begin.FirstSaveUnixSeconds)
            { ReleaseMark = begin.ReleaseMark };
            var png = new SkiaPngRasterDecoder();
            var externalRenderer = new SkiaNativeOutputOverlays((encoded, internalMark, ct) => StampBitmapDecoder.Decode(encoded, internalMark, ct, png));
            var receipt = begin.Format == "PDF" ? PdfDocumentOutputWriter.Prepare(plan, rasterDecoder: new SkiaRasterPageDecoder(), pdfAppearance: new SkiaPdfAnnotationAppearance(), externalRenderer: externalRenderer) :
                plan.Pages.All(page => page.Page.Raster is not null) ? RasterTiffDocumentOutputWriter.Prepare(plan, rasterizer: new SkiaAnnotationRasterizer(), rasterPixels: new SkiaRasterPageDecoder(), externalRenderer: externalRenderer) :
                TiffDocumentOutputWriter.Prepare(plan, rasterizer: new SkiaAnnotationRasterizer(), rasterPixels: new SkiaRasterPageDecoder(), pdfAppearance: new SkiaPdfAnnotationAppearance(), externalRenderer: externalRenderer);
            if (plan.ReleaseMark is not null) receipt = ArchiveReleaseMetadataWriter.Write(plan, receipt);
            for (int index = 0; index < receipt.Pages.Length; index += SourcePreparationProtocol.BatchPages)
            {
                var batch = receipt.Pages.AsSpan(index, Math.Min(SourcePreparationProtocol.BatchPages, receipt.Pages.Length - index)).ToArray();
                Write(output, prefix, new("Pages", receipt.PageCount, receipt.Bytes, begin.Format, batch));
            }
            Write(output, prefix, new("Ready", receipt.PageCount, receipt.Bytes, begin.Format, [], receipt.Sha256) { ReleaseMark = plan.ReleaseMark?.Value, TiffDiagnostics = measurement.Snapshot() }); return 0;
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
            try { Write(output, prefix, new("Error", 0, 0, "", [], Error: code) { FileFailureHResult = WorkerFileFailure.Capture(error),
                OutputRefusal = (error as UnsupportedDocumentFeaturesException)?.Reason }); } catch { /* Owner may already have closed the pipe. */ }
            return 4;
        }
    }

    /// <summary>Checks frame length before allocation; no source-sized/whole-graph JSON can enter the host.</summary>
    private static NativeOutputInput Read(Stream input, byte[] prefix)
    {
        input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 1 or > NativeOutputProtocol.MaximumAnnotationFrameBytes) throw new InvalidDataException("Unbounded native output input.");
        byte[] json = new byte[length]; input.ReadExactly(json);
        var frame = JsonSerializer.Deserialize<NativeOutputInput>(json) ?? throw new InvalidDataException("Missing native output input.");
        NativeOutputProtocol.Validate(frame);
        if (frame.Kind != "Annotation" && length > NativeOutputProtocol.MaximumFrameBytes) throw new InvalidDataException("Unbounded native metadata frame.");
        return frame;
    }

    /// <summary>Uses the shared bounded native metadata reply; Ready conveys no DB/save authority.</summary>
    private static void Write(Stream output, byte[] prefix, SourcePreparationReply reply)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply);
        if (json.Length is < 1 or > SourcePreparationProtocol.MaximumReplyBytes) throw new InvalidDataException("Unbounded native output reply.");
        BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Flush();
    }
}
