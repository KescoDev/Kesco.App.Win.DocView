namespace DocView.Domain;

/// <summary>Имя и идентификатор запроса текущего оператора; XML получается только при явном открытии.</summary>
public sealed record SavedQuerySummary(int Id, string Name);
/// <summary>Собственные исходные XML и имя как снимок условной записи и удаления; содержимое нельзя журналировать.</summary>
public sealed record SavedQuerySnapshot(int Id, string Name, string Xml);
/// <summary>Ограниченная страница постоянного порядка имён с дополнительной серверной строкой продолжения.</summary>
public sealed record SavedQueryPage(IReadOnlyList<SavedQuerySummary> Items, bool HasMore);

/// <summary>Результат разрешённого изменения сохранённого запроса; повторные попытки не подразумеваются.</summary>
public enum SavedQueryOutcome
{
    /// <summary>Запись или удаление успешно зафиксированы.</summary>
    Completed,
    /// <summary>Существующее имя требует явного подтверждения перезаписи в интерфейсе.</summary>
    NameConflict,
    /// <summary>Источник или подтверждённый конфликт изменились после чтения.</summary>
    Changed,
    /// <summary>Источник больше недоступен или отсутствует.</summary>
    Missing,
    /// <summary>Не удалось определить единственного текущего оператора.</summary>
    NoOperator,
    /// <summary>Повторы существующих владельца и имени делают безопасную перезапись неоднозначной.</summary>
    AmbiguousName,
    /// <summary>Прежние кодировка и размер столбца не сохраняют исходные имя или XML без потерь.</summary>
    EncodingUnsupported
}

/// <summary>Подтверждённый результат изменения с необязательным зафиксированным конфликтом, требующим явного решения.</summary>
public sealed record SavedQueryReceipt(SavedQueryOutcome Outcome, int? Id = null, SavedQuerySnapshot? Conflict = null);

/// <summary>Подтверждённые независимые исходные команды, сохраняемые при ошибке последующего шага сохранённого запроса.</summary>
[Flags]
public enum SavedQueryConfirmedSteps
{
    /// <summary>Завершение исходного изменения не наблюдалось.</summary>
    None = 0,
    /// <summary>Явно подтверждённый конфликтующий запрос удалён.</summary>
    ConflictDeleted = 1,
    /// <summary>Исходное сохранение или переименование завершено для фактически возвращённого идентификатора источника.</summary>
    SourceWritten = 2,
    /// <summary>Явно запрошенное удаление запроса завершено.</summary>
    QueryDeleted = 4
}

/// <summary>Неизменный запрос сохранения или переименования; снимки источника и конфликта привязывают запись к явно проверенным пользователем данным.</summary>
/// <remarks>Application validates the XML envelope but saves original text, including reviewable invalid criteria.
/// Source null means save as new. Conflict is supplied only following explicit overwrite confirmation.</remarks>
public sealed class SavedQueryWrite
{
    /// <summary>Исходное непустое имя без скрытого усечения.</summary>
    public string Name { get; }
    /// <summary>Исходный ограниченный XML, а не нормализованная поисковая копия.</summary>
    public string Xml { get; }
    /// <summary>Ожидаемый существующий запрос либо null для создания.</summary>
    public SavedQuerySnapshot? Source { get; }
    /// <summary>Точный конфликт, проверенный и подтверждённый для перезаписи, либо null.</summary>
    public SavedQuerySnapshot? ConfirmedConflict { get; }
    /// <summary>Использует исходный одностолбцовый контракт Rename и порядок записи перед удалением конфликта.</summary>
    public bool RenameOnly { get; }
    /// <summary>Фиксирует ввод и проверяет ограничения идентификаторов и строк до сохранения изменений.</summary>
    public SavedQueryWrite(string name, string xml, SavedQuerySnapshot? source = null, SavedQuerySnapshot? confirmedConflict = null, bool renameOnly = false)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 300) throw new ArgumentException("Query name must contain 1–300 characters.", nameof(name));
        ArgumentNullException.ThrowIfNull(xml);
        if (xml.Length > 262144) throw new ArgumentException("Saved XML exceeds capacity.", nameof(xml));
        Validate(source); Validate(confirmedConflict);
        if (renameOnly && (source is null || source.Xml != xml)) throw new ArgumentException("Rename requires unchanged original XML and an existing source.");
        Name = name; Xml = xml; Source = source; ConfirmedConflict = confirmedConflict; RenameOnly = renameOnly;
    }
    /// <summary>Отклоняет снимки, не соответствующие допустимому зафиксированному чтению.</summary>
    public static void Validate(SavedQuerySnapshot? snapshot)
    {
        if (snapshot is not null && (snapshot.Id <= 0 || snapshot.Name.Length is < 1 or > 300 || snapshot.Xml.Length > 262144))
            throw new ArgumentException("Invalid saved-query snapshot.");
    }
}
