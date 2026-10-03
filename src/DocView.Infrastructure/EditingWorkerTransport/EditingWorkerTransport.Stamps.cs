using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Private stamp bitmap transport sharing the existing observed process/job lifecycle.</summary>
internal sealed partial class EditingWorkerTransport
{
    /// <summary>Streams borrowed source bytes once; accepts pixels only after strict metadata, EOF and actual zero worker exit.</summary>
    internal Task<StampBitmap> DecodeStampAsync(ReadOnlyMemory<byte> encoded, bool internalMark, CancellationToken token)
    {
        var request = new StampBitmapRequest(StampBitmapProtocol.Version, encoded.Length, internalMark);
        StampBitmapProtocol.Validate(request);
        return RunAsync("--stamp-bitmap-v1-stdio", async (input, ct) =>
        {
            await WriteRequestAsync(input, request, StampBitmapProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
            await input.WriteAsync(encoded, ct).ConfigureAwait(false);
        }, async (output, ct) =>
        {
            var reply = await ReadAsync<StampBitmapReply>(output, StampBitmapProtocol.MaximumHeaderBytes, ct).ConfigureAwait(false);
            if (reply.Version != StampBitmapProtocol.Version) throw new InvalidDataException("Unknown stamp reply version.");
            if (reply.Error is not null)
            {
                if (reply.Width != 0 || reply.Height != 0 || reply.DpiX != 0 || reply.DpiY != 0 || reply.ByteCount != 0 ||
                    reply.DecodeMilliseconds != 0 || reply.Error is not ("UnsupportedContent" or "DecodeFailed"))
                    throw new InvalidDataException("Malformed stamp failure.");
                throw new EditingPageRenderFailureException(reply.Error);
            }
            if (reply.Width is < 1 or > PageProtocol.MaxDimension || reply.Height is < 1 or > PageProtocol.MaxDimension ||
                (long)reply.Width * reply.Height > PageProtocol.MaxPixels || reply.ByteCount != (long)reply.Width * reply.Height * 4 ||
                !double.IsFinite(reply.DpiX) || !double.IsFinite(reply.DpiY) || reply.DpiX <= 0 || reply.DpiY <= 0 || reply.DecodeMilliseconds < 0)
                throw new InvalidDataException("Invalid stamp rendition.");
            byte[] pixels = new byte[reply.ByteCount]; await output.ReadExactlyAsync(pixels, ct).ConfigureAwait(false);
            return new StampBitmap(new(reply.Width, reply.Height, pixels), reply.DpiX, reply.DpiY);
        }, TimeSpan.FromSeconds(30), token);
    }
}
