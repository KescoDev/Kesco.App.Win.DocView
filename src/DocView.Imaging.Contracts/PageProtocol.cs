namespace DocView.Imaging.Contracts;

/// <summary>Bounded render request passed only between the file adapter and its owned decoder process.</summary>
/// <remarks>PageIndex is zero-based; rotation is clockwise quarter turns. FilePath is never logged.
/// Optional expected size/format and positive expected page count revalidate an authorized catalog's file facts.
/// These checks do not claim a cryptographic content checksum; zero expected pages means unknown.</remarks>
public sealed record PageRequest(string FilePath, int PageIndex, int MaxWidth, int MaxHeight, int QuarterTurns = 0,
    long? ExpectedBytes=null,string? ExpectedFormat=null,int ExpectedPages=0);

/// <summary>Response header preceding tightly packed opaque BGRA32 pixels; errors contain a stable code, never codec text.</summary>
public sealed record PageReply(int PageCount, int Width, int Height, int ByteCount, string? Error, long DecodeMilliseconds);

/// <summary>One bounded preview frame; ownership of Pixels transfers to the caller, which must not mutate shared UI data.</summary>
/// <remarks>Contains a display rendition only. Original files, annotations and document contents are never rewritten.</remarks>
public sealed record PageFrame(int PageCount, int Width, int Height, byte[] Pixels, long DecodeMilliseconds);

/// <summary>Shared framing and allocation limits enforced on both sides of the decoder process boundary.</summary>
public static class PageProtocol
{
    /// <summary>Maximum UTF-8 JSON header size; binary pixel data follows separately.</summary>
    public const int MaxHeaderBytes = 8192;
    /// <summary>Maximum preview dimension in either direction.</summary>
    public const int MaxDimension = 4096;
    /// <summary>At most four million display pixels, independent of source document dimensions.</summary>
    public const int MaxPixels = 4_000_000;
    /// <summary>Rejects unbounded dimensions and invalid page/rotation values before opening a file.</summary>
    public static void Validate(PageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.FilePath) || request.FilePath.Length > 2048 || request.PageIndex < 0 ||
            request.MaxWidth is < 1 or > MaxDimension || request.MaxHeight is < 1 or > MaxDimension ||
            request.QuarterTurns is < 0 or > 3||request.ExpectedBytes is <=0||request.ExpectedPages<0||
            request.ExpectedFormat is not(null or "TIF" or "PDF")) throw new ArgumentException("Invalid render request.");
    }

    /// <summary>Fits a display rendition without exceeding dimensions or pixel capacity; source aspect ratio is preserved.</summary>
    public static (int Width, int Height) Fit(double width, double height, int maxWidth, int maxHeight)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new InvalidDataException("Invalid page dimensions.");
        double scale = Math.Min(Math.Min(maxWidth / width, maxHeight / height), Math.Sqrt(MaxPixels / width / height));
        return (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
    }
}
