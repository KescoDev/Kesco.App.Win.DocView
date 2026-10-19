using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Прежние значения направления, сохранённые независимо от почтового транспорта.</summary>
public enum FaxDirection
{
    /// <summary>Полученный факс, Direction=1.</summary>
    Incoming = 1,
    /// <summary>Отправленный факс, Direction=2.</summary>
    Outgoing = 2
}
/// <summary>Исходные свойства FaxIn/FaxOut. Пустые серверные сведения остаются пустыми, а не выдуманными нулевыми измерениями.</summary>
public sealed record FaxTransferFacts(string Csid, string SenderAddress, string RecipientAddress,
    string Modem, string Speed, string Duration, string ReceivedPages, string SentPages, int? EditorId,
    DateTimeOffset? Edited, string StatusMessage = "", string EditorName = "")
{
    /// <inheritdoc />
    public override string ToString() => nameof(FaxTransferFacts);
}
/// <summary>Отдельные наблюдаемые возможности оператора; доступного файла недостаточно для их получения.</summary>
public sealed record FaxRights(bool Read, bool EditIncoming, bool Save, bool MailResend, bool Send);
/// <summary>Отложенная разрешённая строка факса; исходный серверный статус сохраняется без угадывания транспортного перечисления.</summary>
/// <remarks>Status 0 is legacy successful transfer; MarkResend eligibility specifically requires -1.
/// Saved is actual fax-image association, not a mutable server column written by this client.</remarks>
public sealed record FaxSummary(int Id, int FolderId, FaxDirection Direction, short Status, bool Read,
    bool Spam, bool Saved, DateTimeOffset TransferEnded, string Description, string FileName,
    string Sender, string Recipient, Guid Version, FaxRights Rights)
{
    /// <summary>Исходные сведения передачи и редактора только для чтения; ни одно поле не является серверным полем во владении клиента.</summary>
    public FaxTransferFacts? Facts { get; init; }
    /// <summary>Прежняя отметка повторной отправки условна и не должна обобщаться на другие коды статуса.</summary>
    public bool CanMarkResend => Direction == FaxDirection.Outgoing && Status == -1;
    /// <summary>Исключает имена, описания и названия файлов из случайного журнала.</summary>
    public override string ToString() => nameof(FaxSummary);
}
/// <summary>Зафиксированное намерение папки и списка оператора, независимое от активного выбора интерфейса.</summary>
public sealed record FaxPageRequest(int ActorId, int FolderId, FaxDirection Direction, bool UnsavedOnly, int Offset = 0)
{
    /// <summary>Ограничивает список и отклоняет неизвестное направление без обращения к ресурсам сервера.</summary>
    public bool IsValid() => ActorId > 0 && FolderId > 0 && Enum.IsDefined(Direction) && Offset is >= 0 and <= 1000000;
}
/// <summary>Не более 100 строк на странице; запоздавшие файлы видны как строки для последующего явного поиска.</summary>
public sealed record FaxPage(ImmutableArray<FaxSummary> Items, bool HasMore);
/// <summary>Явные отдельные действия входящих факсов; обработка уведомлений их не выполняет.</summary>
public enum FaxMutationKind
{
    /// <summary>Заменяет Description зафиксированного входящего факса.</summary>
    Description,
    /// <summary>Задаёт Spam зафиксированным логическим значением, а не переключает позднейшую строку интерфейса.</summary>
    Spam,
    /// <summary>Задаёт прочтение только зафиксированного факса.</summary>
    Read
}
/// <summary>Одно зафиксированное изменение. Поставщик перепроверяет текущих оператора и строку; новые серверные поля не присваиваются.</summary>
public sealed record FaxMutation(Guid IntentId, int ActorId, int FaxId, Guid Version, FaxMutationKind Kind,
    string Description = "", bool Value = false);
/// <summary>Зафиксированный исходный набор прочтения SetField; всем строкам присваивается одинаковый явный бит.</summary>
public sealed record FaxReadBatch(Guid IntentId, int ActorId, int FolderId, ImmutableArray<FaxReadTarget> Targets, bool Value)
{
    /// <summary>Ограничивает текущий видимый набор и отклоняет повторные и пустые идентификаторы до чтения и записи.</summary>
    public bool IsValid() => IntentId != Guid.Empty && ActorId > 0 && FolderId > 0 && !Targets.IsDefaultOrEmpty && Targets.Length <= 100 &&
        Targets.All(target => target is not null && target.Id > 0 && target.Version != Guid.Empty) && Targets.Select(target => target.Id).Distinct().Count() == Targets.Length;
}
/// <summary>Неизменные идентификатор и версия факса, не заменяемые позднейшим выбором интерфейса.</summary>
public sealed record FaxReadTarget(int Id, Guid Version);
/// <summary>Зафиксированный запрос сервера факсов. Подключение реального отправителя блокируется до появления установленного контракта.</summary>
public sealed record FaxSendRequest(Guid IntentId, int ActorId, int FaxId, Guid Version,
    string Recipient, string Number, string Subject)
{
    /// <summary>Необязательные исходные данные справочника; реальная сборка зависимостей предоставляет независимые полномочия DS_person.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FaxRecipientSelection? DirectoryRecipient { get; init; }
    /// <summary>Проверяет ограниченные исходные данные без нормализации реального телефонного назначения и пробной отправки.</summary>
    public bool IsValid() => IntentId != Guid.Empty && ActorId > 0 && FaxId > 0 && Version != Guid.Empty &&
        Recipient is { Length: > 0 and <= 512 } && Number is { Length: > 0 and <= 64 } && !Number.Any(char.IsControl) &&
        Subject is { Length: <= 998 } && (DirectoryRecipient is null || DirectoryRecipient.IsValid() &&
            DirectoryRecipient.ActorId == ActorId && DirectoryRecipient.Contact.Name == Recipient && DirectoryRecipient.DialNumber == Number);
    /// <summary>Исключает реальные телефонные назначения из случайного форматирования.</summary>
    public override string ToString() => nameof(FaxSendRequest);
}
