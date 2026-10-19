using System.Collections.Immutable;
using System.Text.Json.Serialization;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Замкнутый набор команд запуска; получение команды не даёт архивного доступа и не разрешает действие.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ActivateLaunch), "activate")]
[JsonDerivedType(typeof(TrayLaunch), "tray")]
[JsonDerivedType(typeof(ExitLaunch), "exit")]
[JsonDerivedType(typeof(OpenDocumentLaunch), "document")]
[JsonDerivedType(typeof(OpenFileLaunch), "file")]
[JsonDerivedType(typeof(OpenCatalogLaunch), "catalog")]
[JsonDerivedType(typeof(SearchLaunch), "search")]
[JsonDerivedType(typeof(ComposeMessageLaunch), "message")]
[JsonDerivedType(typeof(CheckSimilarLaunch), "similar")]
[JsonDerivedType(typeof(ConsoleLaunch), "console")]
[JsonDerivedType(typeof(PrintDocumentsLaunch), "print")]
[JsonDerivedType(typeof(LegacySendDocsLaunch), "legacy-senddocs")]
public abstract record LegacyLaunchCommand
{
    /// <summary>Не раскрывает закрытые аргументы команд при случайном структурированном журналировании.</summary>
    public sealed override string ToString() => GetType().Name;

    /// <summary>Проверяет десериализованные значения и результат разбора без ввода-вывода и проверки полномочий.</summary>
    public void Validate()
    {
        switch (this)
        {
            case ActivateLaunch or TrayLaunch or ExitLaunch or ConsoleLaunch: return;
            case OpenDocumentLaunch value:
                if (value.DocumentId is <= 0 || value.ImageId is <= 0 and not -2 ||
                    value.DocumentId is null && value.ImageId is not > 0 || value.Page <= 0) break;
                return;
            case OpenFileLaunch value:
                if (value.Path is { Length: > 0 and <= 2048 } && !value.Path.Contains('\0')) return;
                break;
            case OpenCatalogLaunch value:
                if (value.Path is null) break;
                try { _ = CatalogPath.Parse(value.Path); return; }
                catch (ArgumentException) { throw new LegacyLaunchException("LaunchCatalogPathInvalid"); }
            case SearchLaunch value:
                if (value.CriteriaXml is { Length: > 0 and <= LegacyLaunchRequest.MaximumCharacters })
                { value.Callback?.Validate(); return; }
                break;
            case ComposeMessageLaunch value:
                if (value.DocumentId <= 0 || value.Message is null || value.Message.Length > 10000 || value.Message.Contains('\0')) break;
                ValidateIds(value.EmployeeIds, allowEmpty: true); return;
            case CheckSimilarLaunch value:
                if (value.TypeId <= 0 || value.DocumentId < 0 || value.Number is null || value.Number.Length > 1000 || value.Callback is null) break;
                if (value.PersonSearchMode > 2) break;
                if (!value.PersonIds.IsDefault) ValidateIds(value.PersonIds,allowEmpty:true);
                value.Callback.Validate(); return;
            case PrintDocumentsLaunch value: ValidateIds(value.DocumentIds); return;
            case LegacySendDocsLaunch value:
                ValidateIds(value.DocumentIds); if (value.MaximumFileBytes < 0 || value.Email is null || value.Email.Length > 1000) break;
                return;
        }
        throw new LegacyLaunchException("LaunchCommandInvalid");
    }

    private static void ValidateIds(ImmutableArray<int> ids, bool allowEmpty = false)
    {
        if (ids.IsDefault || ids.Length > 10000 || !allowEmpty && ids.IsEmpty || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            throw new LegacyLaunchException("LaunchIdentitiesInvalid");
    }
}

/// <summary>Восстановить и активировать основное окно владельца.</summary>
public sealed record ActivateLaunch : LegacyLaunchCommand;
/// <summary>Исходный запрос из области уведомлений; обработчики сообщают фактически доступное поведение представления.</summary>
public sealed record TrayLaunch : LegacyLaunchCommand;
/// <summary>Запрос закрытия, равнозначный пользовательскому; отмена при несохранённых правках должна оставаться доступной.</summary>
public sealed record ExitLaunch : LegacyLaunchCommand;
/// <summary>Идентификатор изображения может определить реальный документ; -2 означает исходное представление по умолчанию, страница нумеруется с единицы.</summary>
public sealed record OpenDocumentLaunch(int? DocumentId, int? ImageId, int Page = 1, bool NewWindow = true, bool Replicate = false) : LegacyLaunchCommand;
/// <summary>Зафиксированное локальное или UNC-имя файла или каталога; существование и полномочия получения проверяет обработчик.</summary>
public sealed record OpenFileLaunch(string Path) : LegacyLaunchCommand;
/// <summary>Исходный путь каталога, независимо определяемый и разрешаемый существующей навигацией.</summary>
public sealed record OpenCatalogLaunch(string Path) : LegacyLaunchCommand;
/// <summary>Исходные отделённые критерии поиска; маршрут обратного вызова отделён от поиска и SQL.</summary>
public sealed record SearchLaunch(string CriteriaXml, LaunchCallback? Callback = null) : LegacyLaunchCommand;
/// <summary>Предварительно заполняет управляемый редактор внутреннего сообщения; разбор команды напрямую не отправляет.</summary>
public sealed record ComposeMessageLaunch(int DocumentId, string Message, ImmutableArray<int> EmployeeIds, bool OpenDocument = false, bool CheckAll = false) : LegacyLaunchCommand;
/// <summary>Исходные критерии чтения Similar и владелец ответа без выдуманного необязательного сетевого обратного вызова.</summary>
public sealed record CheckSimilarLaunch(int TypeId, string Number, DateOnly? Date, int DocumentId, LaunchCallback Callback,
    ImmutableArray<int> PersonIds = default, byte PersonSearchMode = 0, bool ReturnElectronicForm = false) : LegacyLaunchCommand
{
    /// <summary>Старые вызовы и отсутствующие переданные поля сохраняют исходный пустой список лиц.</summary>
    public ImmutableArray<int> PersonIds { get; init; } = PersonIds.IsDefault ? [] : PersonIds;
}
/// <summary>Исходный переключатель диагностической консоли; не разрешает журналировать исходные аргументы.</summary>
public sealed record ConsoleLaunch(bool Enabled) : LegacyLaunchCommand;
/// <summary>Зафиксированные идентификаторы исходной подготовки и подтверждения печати.</summary>
public sealed record PrintDocumentsLaunch(ImmutableArray<int> DocumentIds) : LegacyLaunchCommand;
/// <summary>Исходный действующий метод SendDoc только разбирал значения и не выполнял отправку.</summary>
public sealed record LegacySendDocsLaunch(ImmutableArray<int> DocumentIds, int MaximumFileBytes, string Email) : LegacyLaunchCommand;

/// <summary>Зафиксированные прежние параметры ответа; не являются неявным разрешением обращаться к переданному адресу.</summary>
public sealed record LaunchCallback(long? WindowHandle, string Control, string Key, string Url)
{
    /// <summary>Ограничивает исходный идентификатор ответа; проверка полномочий обработчиком обязательна.</summary>
    public void Validate()
    {
        if (WindowHandle is <= 0 || WindowHandle is null && (string.IsNullOrEmpty(Key) || string.IsNullOrEmpty(Control) || string.IsNullOrEmpty(Url)) ||
            Control is null || Key is null || Url is null || Control.Length > 256 || Key.Length > 512 || Url.Length > 2048)
            throw new LegacyLaunchException("LaunchCallbackInvalid");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(LaunchCallback);
}

/// <summary>Один ограниченный закрытый пакет. Идентификатор запроса устраняет дубликаты доставки, но не предоставляет полномочий документа.</summary>
public sealed record LegacyLaunchRequest(Guid RequestId, DateTimeOffset IssuedAtUtc, ImmutableArray<LegacyLaunchCommand> Commands)
{
    /// <summary>Ограниченная ёмкость метаданных команды и XML, независимая от размеров содержимого документов.</summary>
    public const int MaximumCharacters = 32768;
    /// <summary>Не более одного ограниченного набора в транспортном пакете.</summary>
    public const int MaximumCommands = 32;
    /// <summary>Проверяет переданный неизменный ввод; фактические проверки времени, дубликатов и прав выполняются при диспетчеризации.</summary>
    public void Validate()
    {
        if (RequestId == Guid.Empty || Commands.IsDefaultOrEmpty || Commands.Length > MaximumCommands || IssuedAtUtc.Offset != TimeSpan.Zero)
            throw new LegacyLaunchException("LaunchPacketInvalid");
        foreach (var command in Commands) { if (command is null) throw new LegacyLaunchException("LaunchCommandInvalid"); command.Validate(); }
    }
    /// <inheritdoc />
    public override string ToString() => nameof(LegacyLaunchRequest);
}

/// <summary>Постоянная безопасная проблема запуска без пути, XML, текста сообщения и SQL.</summary>
public sealed class LegacyLaunchException(string issueCode) : Exception(issueCode)
{
    /// <summary>Диагностический код из замкнутого набора, предоставляемый только доверенной реализацией.</summary>
    public string IssueCode { get; } = issueCode;
}

/// <summary>Транспортный допуск и фактическое выполнение намеренно имеют разные квитанции.</summary>
public enum LegacyLaunchOutcome
{
    /// <summary>Принято, но ещё не выполнено.</summary>
    Queued,
    /// <summary>Подключённый обработчик завершил запрос.</summary>
    Completed,
    /// <summary>Исходная команда не имеет действия либо пользователь отказался от него.</summary>
    NoAction,
    /// <summary>Явный отказ по возможности, полномочиям или проверке.</summary>
    Refused,
    /// <summary>Тот же идентификатор запроса уже зафиксирован; повторного выполнения нет.</summary>
    Duplicate,
    /// <summary>Истёк конечный срок доставки или выполнения.</summary>
    Expired,
    /// <summary>Ограниченная очередь или текущий интерфейс не могут принять запрос.</summary>
    Busy,
    /// <summary>Завершение владельца отклоняет новую работу и дожидается существующих задач.</summary>
    ShuttingDown,
    /// <summary>Результат транспорта или обработчика неизвестен; автоматическое повторение запрещено.</summary>
    Unknown
}
/// <summary>Безопасный результат; идентификатор запроса служит только для связи, а не архивных полномочий.</summary>
public sealed record LegacyLaunchReceipt(Guid RequestId, LegacyLaunchOutcome Outcome, string IssueCode);
