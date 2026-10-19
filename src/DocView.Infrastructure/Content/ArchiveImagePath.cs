using System.Globalization;

namespace DocView.Infrastructure;

/// <summary>Прежнее правило архивных имён DocumentEnvironment.GetFileNameFromID; используется только файловым адаптером и инструментами тестовых данных.</summary>
public static class ArchiveImagePath
{
    /// <summary>Строит путь по идентификатору внутри настроенного корня; расширения ограничены поддерживаемыми форматами документов.</summary>
    public static string Resolve(string root, int imageId, string format)
    {
        if (imageId <= 0 || !Path.IsPathFullyQualified(root)) throw new ArgumentException("Invalid archive location.");
        string extension = format.ToUpperInvariant() switch { "PDF" => ".pdf", "TIF" or "TIFF" => ".tif", _ => throw new NotSupportedException("Unsupported image format.") };
        string folder = (imageId / 10000).ToString(imageId < 10000000 ? "D4" : "D", CultureInfo.InvariantCulture);
        string name = imageId.ToString(imageId < 10000000 ? "D8" : "D", CultureInfo.InvariantCulture);
        return Path.Combine(Path.GetFullPath(root), folder, name + extension);
    }
}
