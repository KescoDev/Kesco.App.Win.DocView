using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class EditingWorkerTransport
{
    internal Task<bool> IsDomainAdministratorAsync(CancellationToken token) => RunAsync("--domain-administrator-v1-stdio",
        (input, ct) => WriteRequestAsync(input, new { }, 256, ct),
        async (output, ct) => (await ReadAsync<DomainAdministratorReply>(output, 256, ct).ConfigureAwait(false)).Allowed,
        TimeSpan.FromSeconds(30), token);
    internal Task<byte[]> EncodeStampBmpAsync(PageFrame frame, double dpiX, double dpiY, CancellationToken token)
    {
        var request = new StampBmpRequest(frame.Width, frame.Height, dpiX, dpiY); StampBmpProtocol.Validate(request);
        if (frame.Pixels.Length != (long)frame.Width * frame.Height * 4) throw new ArgumentException("Invalid stamp pixels.");
        return RunAsync("--stamp-bmp-v1-stdio", async (input, ct) =>
        {
            await WriteRequestAsync(input, request, 1024, ct).ConfigureAwait(false); await input.WriteAsync(frame.Pixels, ct).ConfigureAwait(false);
        }, async (output, ct) =>
        {
            var reply = await ReadAsync<StampBmpReply>(output, 256, ct).ConfigureAwait(false);
            if (reply.Bytes != (long)frame.Width * frame.Height * 4 + 54 || reply.Bytes > StampBmpProtocol.MaximumBytes) throw new InvalidDataException("Invalid stamp BMP receipt.");
            byte[] bmp = new byte[reply.Bytes]; await output.ReadExactlyAsync(bmp, ct).ConfigureAwait(false); return bmp;
        }, TimeSpan.FromSeconds(30), token);
    }
}
