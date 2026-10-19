using System.Globalization;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Зафиксированная локальная версия файла для окна свойств, а не архивный идентификатор документа.</summary>
public sealed record LocalImageFileFacts60(string Path, long Bytes, DateTime CreatedUtc, DateTime WrittenUtc);

/// <summary>Ввод-вывод свойств файла и переименование описания сканера по исходным правилам вне обработчиков представления.</summary>
public static class LocalImageFileProperties60
{
    /// <summary>Получает фактические метаданные вне потока представления.</summary>
    public static Task<LocalImageFileFacts60> ReadAsync(string path, CancellationToken token)
        => Task.Run(() => { token.ThrowIfCancellationRequested(); return Read(path); }, token);

    private static LocalImageFileFacts60 Read(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Expected absolute file path.", nameof(path));
        var file = new FileInfo(Path.GetFullPath(path));
        return new(file.FullName, file.Length, file.CreationTimeUtc, file.LastWriteTimeUtc);
    }

    /// <summary>Сохраняет время сканирования, отклоняет изменившийся ввод и не перезаписывает другой файл.</summary>
    public static Task<string> RenameScanAsync(LocalImageFileFacts60 captured, string description, CancellationToken token)
    {
        string target = ScanRenameTarget(captured, description);
        return Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            if (Read(captured.Path) != captured) throw new IOException("Исходный файл изменился. Откройте свойства заново.");
            if (string.Equals(captured.Path, target, StringComparison.OrdinalIgnoreCase)) return captured.Path;
            token.ThrowIfCancellationRequested();
            File.Move(captured.Path, target, overwrite: false);
            // Подтверждённое переименование переживает отмену после операции файловой системы.
            return target;
        }, token);
    }

    /// <summary>Проверяет предлагаемое описание до закрытия активного редактора владельцем окна.</summary>
    public static string ScanRenameTarget(LocalImageFileFacts60 captured, string description)
    {
        ArgumentNullException.ThrowIfNull(captured); ArgumentNullException.ThrowIfNull(description);
        if (description.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || description.EndsWith(' ') || description.EndsWith('.') || description.Length > 200)
            throw new ArgumentException("Описание содержит недопустимые символы имени файла.", nameof(description));
        if (!ScanFileMetadata.Supports(captured.Path, IncomingFolderKind.Scanner)) throw new ArgumentException("Not a scanner file.", nameof(captured));
        var date = ScanFileMetadata.Parse(Path.GetFileName(captured.Path), captured.CreatedUtc.Year)?.Date ?? captured.CreatedUtc.ToLocalTime();
        string name = description.Length == 0 ? "_" + date.ToString("MMddHHmmss", CultureInfo.InvariantCulture)
            : description + "_" + date.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        return Path.Combine(Path.GetDirectoryName(captured.Path)!, name + Path.GetExtension(captured.Path).ToLowerInvariant());
    }
}
