using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    /// <summary>Consumes an owned cancellable producer sequentially; exact count, byte budgets, EOF and zero exit gate publication.</summary>
    internal Task<PageFrame> ComposeStampsAsync(PageFrame frame, StampCompositionRequest request,
        IAsyncEnumerable<EncodedStampLayer> layers, CancellationToken token) => RunAsync("--stamp-compose-v1-stdio", async (input, ct) =>
    {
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
            await WriteRequestAsync(input, header, StampCompositionProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
            await input.WriteAsync(layer.Encoded, ct).ConfigureAwait(false);
        }
        if (count != request.LayerCount) throw new InvalidDataException("Incomplete stamp producer.");
    }, async (output, ct) =>
    {
        var reply = await ReadAsync<StampCompositionReply>(output, StampCompositionProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
        if (reply.Version != StampCompositionProtocol.Version) throw new InvalidDataException("Unknown stamp composition version.");
        if (reply.Error is not null)
        {
            if (reply.Width != 0 || reply.Height != 0 || reply.PageCount != 0 || reply.ByteCount != 0 || reply.ElapsedMilliseconds != 0 ||
                reply.Error is not ("UnsupportedContent" or "DecodeFailed")) throw new InvalidDataException("Malformed stamp composition failure.");
            throw new EditingPageRenderFailureException(reply.Error);
        }
        if (reply.Width != request.Width || reply.Height != request.Height || reply.PageCount != request.PageCount ||
            reply.ByteCount != (long)request.Width * request.Height * 4 || reply.ElapsedMilliseconds < 0)
            throw new InvalidDataException("Invalid stamp composition output.");
        byte[] pixels = new byte[reply.ByteCount]; await output.ReadExactlyAsync(pixels, ct).ConfigureAwait(false);
        // A base file stamp does not describe DB overlays. Never forward base-only evidence into rendition reuse.
        return new PageFrame(frame.PageCount, frame.Width, frame.Height, pixels, checked(frame.DecodeMilliseconds + reply.ElapsedMilliseconds),
            SourceEvidence: frame.SourceEvidence, StampView: frame.StampView) { SourceGeometry = frame.SourceGeometry };
    }, TimeSpan.FromSeconds(30), token);
}
