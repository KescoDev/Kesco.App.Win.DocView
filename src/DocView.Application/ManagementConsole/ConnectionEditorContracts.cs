namespace DocView.Application;

/// <summary>Несекретное происхождение, показываемое отдельно для каждого прежнего ключа.</summary>
public sealed record ConnectionSummary(string Key, string Source, string Server, string Database, string Authentication, string? Issue);
/// <summary>Результат явного действия черновика, а не исключение поставщика и значение соединения.</summary>
public sealed record ConnectionEditResult(bool Success, string Code);
/// <summary>Секретный черновик в памяти под управлением владельца. Сериализация, журналирование и открытые резервные копии запрещены.</summary>
public interface IConnectionDraft
{
    ConnectionSummary Summary { get; }
    IReadOnlyDictionary<string, string> DisplayFields { get; }
    bool Changed { get; }
    /// <summary>Исходные старые и новые значения только для проверки Save в действующем терминале; различия не сериализуются.</summary>
    IReadOnlyList<string> Differences => [];
    ConnectionEditResult SetField(string name, string value);
    ConnectionEditResult SetConnectionString(string value);
    ConnectionEditResult Validate();
    Task<ConnectionEditResult> TestAsync(CancellationToken token = default);
    ConnectionEditResult Save();
}
/// <summary>Явный редактор оператора, отдельный от начального определения только для чтения.</summary>
public interface IManagementConnectionEditor
{
    IConnectionDraft Open(string key);
}
