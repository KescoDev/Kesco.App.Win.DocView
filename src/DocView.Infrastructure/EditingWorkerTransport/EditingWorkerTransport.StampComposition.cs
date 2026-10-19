using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Последовательно использует собственного отменяемого отправителя; точное количество, пределы байтов, конец потока и нулевой выход разрешают выдачу.</summary>
    internal Task<PageFrame> ComposeStampsAsync(PageFrame frame, StampCompositionRequest request,
        IAsyncEnumerable<EncodedStampLayer> layers, CancellationToken token) => RunAsync("--stamp-compose-v1-stdio", async (input, ct) =>
    {
        logger.LogInformation("Stamp composition base {Width}x{Height}, pages {PageCount}, layers {LayerCount}, source evidence {SourceEvidencePresent}, source geometry {SourceGeometryPresent}, stamp view {StampViewPresent}, native {NativeWidth}x{NativeHeight}, DPI {DpiX}/{DpiY}",
            frame.Width, frame.Height, frame.PageCount, request.LayerCount, frame.SourceEvidence is not null, frame.SourceGeometry is not null,
            frame.StampView is not null, request.Page.Width, request.Page.Height, request.Page.DpiX, request.Page.DpiY);
        await WriteRequestAsync(input, request, StampCompositionProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
        await input.WriteAsync(frame.Pixels, ct).ConfigureAwait(false);
        int count = 0; long total = 0;
        await foreach (var layer in layers.WithCancellation(ct).ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested(); ArgumentNullException.ThrowIfNull(layer);
            var header = new StampCompositionLayerHeader(layer.Placement, layer.InternalMark, layer.Encoded.Length);
            StampCompositionProtocol.Validate(header); total += layer.Encoded.Length;
            if (++count > request.LayerCount || total > StampCompositionProtocol.MaximumEncodedBytes)
                throw new InvalidDataException("Stamp producer exceeded input budget.");
            if (count <= 32) logger.LogInformation("Stamp layer {LayerIndex}, position {StampX}/{StampY}, saved rotation {SavedPageRotation}, stamp rotation {StampRotation}, internal {InternalMark}, bytes {EncodedBytes}",
                count - 1, layer.Placement.X, layer.Placement.Y, layer.Placement.SavedPageRotation, layer.Placement.StampRotation, layer.InternalMark, layer.Encoded.Length);
            await WriteRequestAsync(input, header, StampCompositionProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
            await input.WriteAsync(layer.Encoded, ct).ConfigureAwait(false);
        }
        if (count != request.LayerCount) throw new InvalidDataException("Incomplete stamp producer.");
        logger.LogInformation("Stamp producer captured {CapturedEntries}, omitted {OmittedEntries}, truncated {Truncated}, total encoded bytes {Bytes}", Math.Min(count, 32), Math.Max(0, count - 32), count > 32, total);
    }, async (output, ct) =>
    {
        var reply = await ReadAsync<StampCompositionReply>(output, StampCompositionProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
        if (reply.Version != StampCompositionProtocol.Version) throw new InvalidDataException("Unknown stamp composition version.");
        if (reply.Error is not null)
        {
            TiffDiagnosticLogging.BinaryIdentity(logger, executable);
            logger.LogWarning("Stamp composition refused at {Stage}, outcome {Outcome}, base {Width}x{Height}, layers {LayerCount}", "StampComposition", reply.Error, request.Width, request.Height, request.LayerCount);
            if (reply.Width != 0 || reply.Height != 0 || reply.PageCount != 0 || reply.ByteCount != 0 || reply.ElapsedMilliseconds != 0 ||
                reply.Error is not ("UnsupportedContent" or "DecodeFailed")) throw new InvalidDataException("Malformed stamp composition failure.");
            throw new EditingPageRenderFailureException(reply.Error);
        }
        if (reply.Width != request.Width || reply.Height != request.Height || reply.PageCount != request.PageCount ||
            reply.ByteCount != (long)request.Width * request.Height * 4 || reply.ElapsedMilliseconds < 0)
            throw new InvalidDataException("Invalid stamp composition output.");
        byte[] pixels = new byte[reply.ByteCount]; await output.ReadExactlyAsync(pixels, ct).ConfigureAwait(false);
        logger.LogInformation("Stamp composition result {Width}x{Height}, pages {PageCount}, source evidence {SourceEvidencePresent}, source geometry {SourceGeometryPresent}, stamp view {StampViewPresent}",
            reply.Width, reply.Height, reply.PageCount, false, frame.SourceGeometry is not null, frame.StampView is not null);
        // Отметка базового файла не описывает наложения базы данных. Не передаём свидетельства только базового слоя для повторного использования отображения.
        return new PageFrame(frame.PageCount, frame.Width, frame.Height, pixels, checked(frame.DecodeMilliseconds + reply.ElapsedMilliseconds),
            SourceEvidence: null, StampView: frame.StampView) { SourceGeometry = frame.SourceGeometry, PdfDiagnostics = frame.PdfDiagnostics, HasMissingRasterBlocks = frame.HasMissingRasterBlocks };
    }, TimeSpan.FromSeconds(30), token);
}
