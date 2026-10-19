namespace DocView.Domain;

/// <summary>Ищет зарегистрированных редакторов документа или электронной формы; списки объединяются через OR, как прежде.</summary>
public sealed class RecordedEditorCriterion : DocumentCriterion
{
    /// <summary>True выбирает разрешённое представление электронной формы, false — метаданные документа.</summary>
    public bool ElectronicForm { get; }
    /// <summary>Неизменные непустые идентификаторы сотрудников.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Прежний запрос ChangedByMe дополнительно требует существующую запись сотрудника.</summary>
    public bool RequireEmployeeRecord { get; }
    /// <summary>Фиксирует явных зарегистрированных редакторов; неверный XML не заменяется текущим сотрудником.</summary>
    public RecordedEditorCriterion(bool electronicForm, IReadOnlyList<int> employees, bool requireEmployeeRecord = false)
    {
        ElectronicForm = electronicForm; Employees = new DocumentIdsCriterion(employees).Ids;
        RequireEmployeeRecord = requireEmployeeRecord;
    }
}

/// <summary>Включительный диапазон Money1 в исходной валюте разрешённой электронной формы без преобразования валюты.</summary>
public sealed class FormAmountCriterion : DocumentCriterion
{
    /// <summary>Включительная нижняя сумма либо отсутствие нижнего ограничения.</summary>
    public decimal? Minimum { get; }
    /// <summary>Включительная верхняя сумма либо отсутствие верхнего ограничения.</summary>
    public decimal? Maximum { get; }
    /// <summary>Требует хотя бы одну границу; обратный интервал намеренно не даёт совпадений.</summary>
    public FormAmountCriterion(decimal? minimum, decimal? maximum)
    {
        if (minimum is null && maximum is null) throw new ArgumentException("An amount bound is required.");
        const decimal moneyLimit = 922337203685477.5807m;
        if (minimum > moneyLimit || minimum < -922337203685477.5808m || maximum > moneyLimit || maximum < -922337203685477.5808m)
            throw new ArgumentOutOfRangeException(nameof(minimum), "Amount is outside the stored money range.");
        Minimum = minimum; Maximum = maximum;
    }
}

/// <summary>Дата платежа сопоставляется только типам документов с полем платежа, сохраняя прежнее сопоставление Date2.</summary>
public sealed class PaymentDateCriterion : DocumentCriterion
{
    /// <summary>Полуоткрытый календарный интервал. Условие отсутствия даты этим прежним параметром не поддерживается.</summary>
    public DocumentDateCriterion Bounds { get; }
    /// <summary>Фиксирует непустые границы даты без метаданных инфраструктуры.</summary>
    public PaymentDateCriterion(DocumentDateCriterion bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        if (bounds.Missing) throw new ArgumentException("Payment date requires a date bound.", nameof(bounds));
        Bounds = bounds;
    }
}

/// <summary>Находит документ, связанный с разрешённым договором с любым запрошенным зарегистрированным куратором.</summary>
/// <remarks>Providers resolve the legacy contract-family root; empty means any non-null curator, including zero.</remarks>
public sealed class ContractCuratorCriterion : DocumentCriterion
{
    /// <summary>Подходит любой перечисленный куратор; пустой набор означает любого зарегистрированного куратора.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Фиксирует необязательный неизменный список сотрудников.</summary>
    public ContractCuratorCriterion(IReadOnlyList<int>? employees = null) =>
        Employees = employees is { Count: > 0 } ? new DocumentIdsCriterion(employees).Ids : Array.Empty<int>();
}

/// <summary>Тип документа отмечен как бухгалтерский документ или бухгалтерская справка.</summary>
public sealed class AccountingDocumentCriterion : DocumentCriterion { }

/// <summary>Наличие или отсутствие параметров проводки нулевого типа в записях проводок документа либо договора.</summary>
public sealed class AccountingPostingCriterion : DocumentCriterion
{
    /// <summary>True требует запись проводки, false — отсутствие с теми же фильтрами.</summary>
    public bool Posted { get; }
    /// <summary>Необязательный идентификатор бухгалтерской сущности; ноль остаётся явным прежним значением, а не любой сущностью.</summary>
    public int? AccountingId { get; }
    /// <summary>Фиксирует правила проводки без зависимости от внешнего бухгалтерского каталога.</summary>
    public AccountingPostingCriterion(bool posted, int? accountingId = null)
    {
        if (accountingId is < 0) throw new ArgumentOutOfRangeException(nameof(accountingId));
        Posted = posted; AccountingId = accountingId;
    }
}

/// <summary>Способ участия документа в финансовой операции.</summary>
public enum FinancialDocumentRole
{
    /// <summary>Основание либо подтверждение без посторонних ролей договора и заявки.</summary>
    Either,
    /// <summary>Документ является основанием финансовой операции.</summary>
    Basis,
    /// <summary>Документ подтверждает финансовую операцию.</summary>
    Confirmation
}

/// <summary>Одно условие финансовой операции; отдельные прежние параметры остаются независимыми условиями существования.</summary>
/// <remarks>For example, a type condition and a date condition may match different transactions, as in legacy.
/// Do not turn these into a same-transaction group without recording a new intentional divergence.</remarks>
public sealed class FinancialOperationCriterion : DocumentCriterion
{
    /// <summary>Фильтруемая роль участия.</summary>
    public FinancialDocumentRole Role { get; }
    /// <summary>Наличие либо точное отрицание.</summary>
    public bool Exists { get; }
    /// <summary>Необязательный явный тип операции; пустое прежнее значение означает любой тип.</summary>
    public int? TypeId { get; }
    /// <summary>Необязательная дата финансовой операции; отсутствие границ отличается от отсутствия условия даты.</summary>
    public DocumentDateCriterion? Date { get; }
    /// <summary>Фиксирует одно независимое условие с сохранением прежних правил роли и даты.</summary>
    public FinancialOperationCriterion(FinancialDocumentRole role = FinancialDocumentRole.Either,
        bool exists = true, int? typeId = null, DocumentDateCriterion? date = null)
    {
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        if (typeId is < 0) throw new ArgumentOutOfRangeException(nameof(typeId));
        if (date?.Missing == true) throw new ArgumentException("Operation date requires a date bound.", nameof(date));
        Role = role; Exists = exists; TypeId = typeId; Date = date;
    }
}
