namespace DocView.Imaging.Contracts;

/// <summary>Private worker file formats, deliberately wider than the archive's TIF/PDF storage contract.</summary>
public static class NativeSourceFormat
{
    /// <summary>Whether a local single-frame raster backend is required instead of TIFF/PDF processing.</summary>
    public static bool IsRaster(string? format) => format is "JPG" or "PNG" or "BMP";
    /// <summary>Accepted immutable working-copy encodings; this does not grant conversion/save capability.</summary>
    public static bool IsSupported(string? format) => format is "TIF" or "PDF" || IsRaster(format);
    /// <summary>Canonical private extension for a format whose magic is checked independently.</summary>
    public static string Extension(string format) => format switch
    {
        "TIF" => ".tif",
        "PDF" => ".pdf",
        "JPG" => ".jpg",
        "PNG" => ".png",
        "BMP" => ".bmp",
        _ => throw new NotSupportedException("Unsupported source format.")
    };
    /// <summary>Maps a selected filename without probing, decoding or authorizing its contents.</summary>
    public static string? FromPath(string path) => Path.GetExtension(path).ToUpperInvariant() switch
    {
        ".TIF" or ".TIFF" => "TIF",
        ".PDF" => "PDF",
        ".JPG" or ".JPEG" => "JPG",
        ".PNG" => "PNG",
        ".BMP" => "BMP",
        _ => null
    };
    /// <summary>Checks bounded magic; native decoders still validate the complete file.</summary>
    public static bool Matches(string format, ReadOnlySpan<byte> header) => format switch
    {
        "PDF" => header.IndexOf("%PDF-"u8) >= 0,
        "TIF" => header.Length >= 4 && (header[0] == 'I' && header[1] == 'I' && header[2] is 42 or 43 && header[3] == 0 ||
            header[0] == 'M' && header[1] == 'M' && header[2] == 0 && header[3] is 42 or 43),
        "JPG" => header.Length >= 3 && header[0] == 255 && header[1] == 216 && header[2] == 255,
        "PNG" => header.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        "BMP" => header.StartsWith("BM"u8),
        _ => false
    };
}
