namespace DocView.Application;

/// <summary>Локальная настройка внешней таблицы; ключи свойств не превращаются в идентификаторы SQL и пути файловой системы.</summary>
public sealed record ExternalListColumn(string Key, int Position, double Width, bool Visible);
/// <summary>Независимый профиль источника с сохранением выбора столбцов сканера, обычной папки, входящих и исходящих факсов.</summary>
public sealed record ExternalListProfile(LegacyWorkspaceContext Context, IReadOnlyList<ExternalListColumn> Columns)
{
    /// <summary>Проверяет недоверенные локальные настройки до применения представлением.</summary>
    public void Validate()
    {
        if (Context is not (LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut or LegacyWorkspaceContext.Scaner or LegacyWorkspaceContext.SystemFolder) ||
            Columns is null || Columns.Count is < 1 or > 32 || Columns.Any(column => column is null || string.IsNullOrEmpty(column.Key) || column.Key.Length > 64 ||
                column.Key.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_') || column.Position < 0 || column.Position >= Columns.Count ||
                !double.IsFinite(column.Width) || column.Width is < 35 or > 2000) || Columns.Select(column => column.Key).Distinct().Count() != Columns.Count ||
            Columns.Select(column => column.Position).Distinct().Count() != Columns.Count || !Columns.Any(column => column.Visible))
            throw new InvalidDataException("Invalid external list profile.");
    }
}
/// <summary>Локальные настройки пользователя ОС, отдельные от исходных серверных настроек и доступа к документам.</summary>
public interface IExternalListProfileStore
{
    /// <summary>Отсутствующий профиль возвращает null; повреждение и ошибки доступа наблюдаемы.</summary>
    Task<ExternalListProfile?> ReadAsync(LegacyWorkspaceContext context, CancellationToken token);
    /// <summary>Атомарно заменяет профиль одного источника; настройки другого источника не перезаписывает.</summary>
    Task WriteAsync(ExternalListProfile profile, CancellationToken token);
}
