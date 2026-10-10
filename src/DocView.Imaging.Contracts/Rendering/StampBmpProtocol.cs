namespace DocView.Imaging.Contracts;

public sealed record StampBmpRequest(int Width, int Height, double DpiX, double DpiY);
public sealed record StampBmpReply(int Bytes);
public sealed record DomainAdministratorReply(bool Allowed);
public static class StampBmpProtocol
{
    public const int MaximumBytes = 8 * 1024 * 1024;
    public static void Validate(StampBmpRequest request)
    {
        if (request.Width is < 1 or > PageProtocol.MaxDimension || request.Height is < 1 or > PageProtocol.MaxDimension ||
            (long)request.Width * request.Height * 4 + 54 > MaximumBytes ||
            !double.IsFinite(request.DpiX) || !double.IsFinite(request.DpiY) || request.DpiX <= 0 || request.DpiY <= 0 ||
            request.DpiX > 100000 || request.DpiY > 100000)
            throw new ArgumentException("Stamp crop exceeds the exact BMP budget.");
    }
}
