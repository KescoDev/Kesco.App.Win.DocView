using System.Globalization;

namespace DocView.Infrastructure;

/// <summary>Legacy archive naming rule from DocumentEnvironment.GetFileNameFromID; used only by the file adapter and fixture tools.</summary>
public static class ArchiveImagePath
{
    /// <summary>Builds an ID-derived path inside a configured root; file extensions are restricted to supported document formats.</summary>
    public static string Resolve(string root, int imageId, string format)
    {
        if (imageId <= 0 || !Path.IsPathFullyQualified(root)) throw new ArgumentException("Invalid archive location.");
        string extension = format.ToUpperInvariant() switch { "PDF" => ".pdf", "TIF" or "TIFF" => ".tif", _ => throw new NotSupportedException("Unsupported image format.") };
        string folder = (imageId / 10000).ToString(imageId < 10000000 ? "D4" : "D", CultureInfo.InvariantCulture);
        string name = imageId.ToString(imageId < 10000000 ? "D8" : "D", CultureInfo.InvariantCulture);
        return Path.Combine(Path.GetFullPath(root), folder, name + extension);
    }
}
