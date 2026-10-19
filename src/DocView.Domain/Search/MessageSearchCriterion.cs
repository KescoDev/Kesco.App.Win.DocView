namespace DocView.Domain;

/// <summary>Разрешённая область сообщений архивного поиска, независимая от транспорта и интерфейса.</summary>
public enum MessageSearchScope
{
    /// <summary>Сообщения, видимые во входящем представлении оператора.</summary>
    Incoming,
    /// <summary>Сообщения, видимые в исходящем представлении оператора.</summary>
    Outgoing,
    /// <summary>Любое разрешённое сообщение с необязательными фильтрами отправителя и получателя.</summary>
    FromTo
}

/// <summary>Одно сообщение должно удовлетворять всем зафиксированным фильтрам участников, даты, текста и прочтения.</summary>
/// <remarks>Used by B08 XML search. DIV-024 requires both participant lists on the same message.
/// Lists always use OR internally. Both Read and Unread intentionally produce no match, as in legacy.
/// Hierarchy filters retain the legacy current-principal hierarchy and explicit excluded employee.</remarks>
public sealed class MessageSearchCriterion : DocumentCriterion
{
    /// <summary>Входящие и исходящие определяются относительно разрешённого выполняющего оператора; FromTo использует разрешённые общие сообщения.</summary>
    public MessageSearchScope Scope { get; }
    /// <summary>Подходит любой перечисленный отправитель; пустой список не ограничивает отправителя.</summary>
    public IReadOnlyList<int> Senders { get; }
    /// <summary>Подходит любой перечисленный получатель; пустой список не ограничивает получателя.</summary>
    public IReadOnlyList<int> Recipients { get; }
    /// <summary>Необязательный интервал даты отправки. Поиск отсутствующей даты отличается от отсутствия условия даты.</summary>
    public DocumentDateCriterion? Date { get; }
    /// <summary>Исходный буквальный текст сообщения без нормализации названия и номера.</summary>
    public string Text { get; }
    /// <summary>Поиск вхождения вместо прежнего совпадения начала строки.</summary>
    public bool ContainsText { get; }
    /// <summary>Требует существующую отметку времени прочтения.</summary>
    public bool Read { get; }
    /// <summary>Требует отсутствие отметки времени прочтения.</summary>
    public bool Unread { get; }
    /// <summary>Требует отправителя из представления руководителей выполняющего оператора, исключая самого сотрудника.</summary>
    public int? ManagersExcluding { get; }
    /// <summary>Требует отправителя из представления подчинённых выполняющего оператора, исключая самого сотрудника.</summary>
    public int? SubordinatesExcluding { get; }

    /// <summary>Фиксирует ограниченный неизменный ввод до асинхронного выполнения; поставщики сохраняют ответственность за доступ.</summary>
    public MessageSearchCriterion(MessageSearchScope scope, IReadOnlyList<int>? senders = null,
        IReadOnlyList<int>? recipients = null, DocumentDateCriterion? date = null, string text = "",
        bool containsText = false, bool read = false, bool unread = false,
        int? managersExcluding = null, int? subordinatesExcluding = null)
    {
        if (!Enum.IsDefined(scope)) throw new ArgumentOutOfRangeException(nameof(scope));
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 4000) throw new ArgumentException("Message search text exceeds capacity.", nameof(text));
        if (managersExcluding is <= 0 || subordinatesExcluding is <= 0) throw new ArgumentOutOfRangeException(nameof(managersExcluding));
        if (scope != MessageSearchScope.Incoming && (read || unread || managersExcluding.HasValue || subordinatesExcluding.HasValue))
            throw new ArgumentException("Reading and hierarchy filters require incoming scope.");
        Scope = scope;
        Senders = senders is { Count: > 0 } ? new DocumentIdsCriterion(senders).Ids : Array.Empty<int>();
        Recipients = recipients is { Count: > 0 } ? new DocumentIdsCriterion(recipients).Ids : Array.Empty<int>();
        Date = date; Text = text; ContainsText = containsText; Read = read; Unread = unread;
        ManagersExcluding = managersExcluding; SubordinatesExcluding = subordinatesExcluding;
    }
}
