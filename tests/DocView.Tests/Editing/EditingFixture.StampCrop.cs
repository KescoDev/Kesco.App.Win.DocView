using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Tests;

internal sealed partial class EditingFixture : IEditingStampBitmapEncoder
{
    internal bool StampGrid;
    internal int StampEncodes;
    internal (int Width, int Height, double DpiX, double DpiY)? EncodedStampGrid;
    public Task<byte[]> EncodeStampBmpAsync(PageFrame frame, double dpiX, double dpiY, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); StampEncodes++; EncodedStampGrid = (frame.Width, frame.Height, dpiX, dpiY);
        byte[] result = new byte[54 + checked(frame.Width * frame.Height * 4)]; result[0] = (byte)'B'; result[1] = (byte)'M'; return Task.FromResult(result);
    }
}
