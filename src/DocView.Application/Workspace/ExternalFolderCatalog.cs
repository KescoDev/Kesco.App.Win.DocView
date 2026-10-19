using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Точные прежние значения контекста, включая неиспользуемый Mails и пустой None.</summary>
public enum LegacyWorkspaceContext
{
    /// <summary>Источник не выбран.</summary>
    None = -1,
    /// <summary>Разрешённое архивное дерево.</summary>
    Catalog,
    /// <summary>Папки входящих факсов.</summary>
    FaxIn,
    /// <summary>Папки исходящих факсов.</summary>
    FaxOut,
    /// <summary>Результаты поиска.</summary>
    Found,
    /// <summary>Прежняя папка сканера с сохранением исходного написания.</summary>
    Scaner,
    /// <summary>Обычная папка, выбранная пользователем.</summary>
    SystemFolder,
    /// <summary>Собственная или делегированная работа.</summary>
    WorkFolder,
    /// <summary>Общая работа.</summary>
    SharedWorkFolder,
    /// <summary>Закреплённый архивный документ.</summary>
    Document,
    /// <summary>Зарезервировано в закреплённом источнике; активного поставщика папки нет.</summary>
    Mails
}

/// <summary>Сведения видимой папки факсов; путь является данными источника, а не токеном полномочий.</summary>
public sealed record AuthorizedFaxFolder(int Id, FaxDirection Direction, string Caption, string Path)
{
    /// <inheritdoc />
    public override string ToString() => nameof(AuthorizedFaxFolder);
}
/// <summary>Ограниченная страница источника с сохранением исходного порядка названий.</summary>
public sealed record AuthorizedFaxFolderPage(ImmutableArray<AuthorizedFaxFolder> Items, bool HasMore);
/// <summary>Обнаружение исходного представления факсов подтверждённого пользователя и точная перепроверка каждого открытия.</summary>
public interface IAuthorizedFaxFolderReader
{
    /// <summary>Читает одну ограниченную страницу без настроенного фильтра единственной папки.</summary>
    Task<AuthorizedFaxFolderPage> ReadAsync(int actor, FaxDirection direction, int offset, bool russian, CancellationToken token);
    /// <summary>Перепроверяет точную видимую по SID папку и направление до доступа к файловой системе.</summary>
    Task<AuthorizedFaxFolder?> FindAsync(int actor, int folder, FaxDirection direction, bool russian, CancellationToken token);
}
/// <summary>Исходный позиционный результат локального сервера с независимыми корнями сканера и факсов.</summary>
public sealed record ExternalArchiveServer(int Id, string Name, string ArchivePath, string ScanPath, string FaxPath)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ExternalArchiveServer);
}
/// <summary>Один управляемый неповторяемый исходный поиск с возможными последствиями серверной репликации.</summary>
public interface IExternalArchiveServerReader
{
    /// <summary>Возвращает полные исходные сведения сервера из пяти столбцов либо явную ошибку.</summary>
    Task<IReadOnlyList<ExternalArchiveServer>> ReadAsync(int actor, CancellationToken token);
}
/// <summary>Ограниченный допуск файловой системы с независимой проверкой видимости SQL.</summary>
public interface IExternalDirectoryAccess
{
    /// <summary>Проверяет фактический доступ к перечислению от текущего пользователя Windows.</summary>
    Task<bool> CanReadAsync(string path, IncomingFolderKind kind, CancellationToken token);
}
/// <summary>Определение прежних FaxPath и ScanPath по исходникам без угаданных общих ресурсов сервера.</summary>
public sealed class ExternalFolderCatalog(IAuthorizedFaxFolderReader folders, IExternalArchiveServerReader servers, IExternalDirectoryAccess files)
{
    /// <summary>Читает исходную страницу видимых папок SQL без проверки удалённой файловой системы.</summary>
    public Task<AuthorizedFaxFolderPage> ReadFaxAsync(int actor, FaxDirection direction, int offset, bool russian, CancellationToken token)
        => folders.ReadAsync(actor, direction, offset, russian, token);

    /// <summary>Перепроверяет текущие сведения; изменение пути и имени не перенаправляет зафиксированный выбор папки.</summary>
    public async Task<string> ResolveFaxAsync(int actor, AuthorizedFaxFolder captured, CancellationToken token)
    {
        var current = await folders.FindAsync(actor, captured.Id, captured.Direction, true, token).ConfigureAwait(false);
        if (current is null) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (!string.Equals(current.Path, captured.Path, StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        if (Path.IsPathFullyQualified(current.Path))
        {
            if (await files.CanReadAsync(current.Path, IncomingFolderKind.SystemFolder, token).ConfigureAwait(false)) return Path.GetFullPath(current.Path);
        }
        else
        {
            ValidateRelative(current.Path);
            foreach (var server in await servers.ReadAsync(actor, token).ConfigureAwait(false))
            {
                if (string.IsNullOrWhiteSpace(server.FaxPath) || !Path.IsPathFullyQualified(server.FaxPath)) continue;
                string candidate = WithinRoot(server.FaxPath, current.Path);
                if (await files.CanReadAsync(candidate, IncomingFolderKind.SystemFolder, token).ConfigureAwait(false)) return candidate;
            }
        }
        throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
    }

    /// <summary>Корень сканера следует исходному предпочтению сервера; явно настроенная замена должна независимо существовать.</summary>
    public async Task<IReadOnlyList<string>> ReadScannerRootsAsync(int actor, string? configured, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            return [Path.GetFullPath(configured)];
        }
        var roots = (await servers.ReadAsync(actor, token).ConfigureAwait(false))
            .Where(server => !string.IsNullOrWhiteSpace(server.ScanPath)).Select(server => server.ScanPath!).ToArray();
        if (roots.Length == 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (roots.Length > 32) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        if (roots.Any(root => !Path.IsPathFullyQualified(root))) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        // Наличие сообщается каждым ограниченным чтением дерева; недоступные настроенные источники нельзя молча терять.
        return roots.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Прежний потребитель единственного корня, сохранённый для окон получения с независимым владением.</summary>
    public async Task<string> ResolveScannerAsync(int actor, string? configured, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            if (await files.CanReadAsync(configured, IncomingFolderKind.Scanner, token).ConfigureAwait(false)) return Path.GetFullPath(configured);
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        }
        var first = (await servers.ReadAsync(actor, token).ConfigureAwait(false)).FirstOrDefault(server => !string.IsNullOrWhiteSpace(server.ScanPath));
        if (first is not null && Path.IsPathFullyQualified(first.ScanPath) &&
            await files.CanReadAsync(first.ScanPath, IncomingFolderKind.Scanner, token).ConfigureAwait(false)) return Path.GetFullPath(first.ScanPath);
        throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
    }

    /// <summary>Относительный путь источника остаётся внутри реального настроенного корня; выход через диск, устройство и обход каталогов отклоняется.</summary>
    public static string WithinRoot(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) || string.IsNullOrWhiteSpace(relative) ||
            root.StartsWith("\\\\?", StringComparison.Ordinal) || root.StartsWith("\\\\.", StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        ValidateRelative(relative);
        string parent = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string child = Path.GetFullPath(Path.Combine(parent, relative));
        if (!child.StartsWith(parent, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        return child;
    }
    private static void ValidateRelative(string relative)
    {
        if (Path.IsPathRooted(relative) || relative.IndexOfAny([':', '\0', '<', '>', '"', '|', '?', '*']) >= 0 ||
            relative.Any(char.IsControl) || relative.Split(['/', '\\']).Any(p => p is ".." or "." or "" || p.EndsWith('.') || p.EndsWith(' ')))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
    }
}
