using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DocView.Domain;

/// <summary>Правила папки: время создания обычного файла UTC отличается от метаданных сканера и местной резервной даты.</summary>
public enum IncomingFolderKind
{
    /// <summary>Обычные локальные изображения используют время создания UTC и расширенный набор растровых форматов.</summary>
    SystemFolder,
    /// <summary>Папка сканера использует разобранное время сканирования либо местное время создания и принимает только PDF/TIF.</summary>
    Scanner
}
/// <summary>Зафиксированные идентификатор и версия; относительное имя — закрытые данные отображения, не разрешение пути.</summary>
public sealed record IncomingFile(Guid SourceId, string RelativeName, long Length, DateTime CreationUtc,
    DateTime LastWriteUtc, DateTime DisplayDate, string Description, string Version)
{
    /// <summary>Исключает закрытые названия файлов из случайной диагностики.</summary>
    public override string ToString() => nameof(IncomingFile);
}
/// <summary>Страница по ключу с прежним убыванием даты и постоянным разрешением равенства по имени; без полного буфера каталога в интерфейсе.</summary>
public sealed record IncomingFilePage(ImmutableArray<IncomingFile> Items, string? Continuation);
/// <summary>Уведомление наблюдателя означает только устаревание, а не готовность файла.</summary>
public enum IncomingChangeKind
{
    /// <summary>Метаданные или содержимое могли измениться; готовность нужно проверить повторно.</summary>
    Changed,
    /// <summary>Зафиксированное имя исчезло.</summary>
    Removed,
    /// <summary>После переименования появилось новое имя.</summary>
    Renamed,
    /// <summary>Переполнение наблюдателя или очереди требует ограниченной сверки каталога.</summary>
    RescanRequired
}
/// <summary>Одно ограниченное уведомление относительного имени; повторные события не запускают импорт.</summary>
public sealed record IncomingFileChange(IncomingChangeKind Kind, string? RelativeName);

/// <summary>Исходные правила имени ParseScanInfo, изолированные от файлового ввода-вывода и интерфейса.</summary>
public static class ScanFileMetadata
{
    private static readonly Regex Short = new(@"^_(?<stamp>\d{10})", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private static readonly Regex Numeric = new(@"^\d{17}.(tif|pdf)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private static readonly Regex Described = new(@"^(?<descr>.+)_(?<stamp>\d{14})\.(tif|pdf)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    /// <summary>Возвращает метаданные сканирования как местное время без заданного часового пояса либо null для использования CreationTime и имени сканером.</summary>
    public static (DateTime Date, string Description)? Parse(string name, int creationUtcYear)
    {
        if (name is null || name.Length > 1024 || creationUtcYear is < 1 or > 9999) return null;
        string? stamp = null; string description = "";
        if (Regex.IsMatch(name, @"^_\d+", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50)))
        {
            var value = Short.Match(name);
            if (value.Success) stamp = creationUtcYear.ToString("D4", CultureInfo.InvariantCulture) + value.Groups["stamp"].Value;
        }
        else if (name.Length == 21 && Numeric.IsMatch(name)) stamp = name[..14];
        else
        {
            var value = Described.Match(name);
            if (value.Success) { stamp = value.Groups["stamp"].Value; description = value.Groups["descr"].Value; }
        }
        return stamp is not null && DateTime.TryParseExact(stamp, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed) ? (DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified), description) : null;
    }
    /// <summary>Сохраняет исходные наборы форматов; сканер принимает PDF/TIF, обычные папки — также TIFF и растровые форматы.</summary>
    public static bool Supports(string name, IncomingFolderKind kind)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return kind == IncomingFolderKind.Scanner ? extension is ".pdf" or ".tif" :
            kind == IncomingFolderKind.SystemFolder && extension is ".pdf" or ".bmp" or ".jpg" or ".jpeg" or ".gif" or ".pcx" or ".png" or ".tif" or ".tiff";
    }
}
