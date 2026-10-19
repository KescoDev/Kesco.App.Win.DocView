namespace DocView.Imaging.Contracts;

/// <summary>Закрытые форматы файлов рабочего процесса, намеренно шире архивного контракта хранения TIF/PDF.</summary>
public static class NativeSourceFormat
{
    /// <summary>Признак необходимости локального однокадрового растрового механизма вместо обработки TIFF/PDF.</summary>
    public static bool IsRaster(string? format) => format is "JPG" or "PNG" or "BMP";
    /// <summary>Допустимые неизменные кодировки рабочей копии; не дают возможности преобразования и сохранения.</summary>
    public static bool IsSupported(string? format) => format is "TIF" or "PDF" || IsRaster(format);
    /// <summary>Каноническое закрытое расширение формата, чья сигнатура проверяется независимо.</summary>
    public static string Extension(string format) => format switch
    {
        "TIF" => ".tif",
        "PDF" => ".pdf",
        "JPG" => ".jpg",
        "PNG" => ".png",
        "BMP" => ".bmp",
        _ => throw new NotSupportedException("Unsupported source format.")
    };
    /// <summary>Сопоставляет выбранное имя файла без проверки, декодирования и разрешения его содержимого.</summary>
    public static string? FromPath(string path) => Path.GetExtension(path).ToUpperInvariant() switch
    {
        ".TIF" or ".TIFF" => "TIF",
        ".PDF" => "PDF",
        ".JPG" or ".JPEG" => "JPG",
        ".PNG" => "PNG",
        ".BMP" => "BMP",
        _ => null
    };
    /// <summary>Проверяет ограниченную сигнатуру; декодеры формата всё ещё проверяют полный файл.</summary>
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
