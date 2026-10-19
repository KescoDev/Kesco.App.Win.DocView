namespace DocView.Domain;

/// <summary>Searches recorded document or electronic-form editors; lists are OR as in legacy.</summary>
public sealed class RecordedEditorCriterion : DocumentCriterion
{
    /// <summary>True selects the authorized electronic-form view, false selects document metadata.</summary>
    public bool ElectronicForm { get; }
    /// <summary>Immutable nonempty employee identities.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>The legacy ChangedByMe query additionally requires an existing employee record.</summary>
    public bool RequireEmployeeRecord { get; }
    /// <summary>Captures explicit recorded editors; never substitutes the current employee for malformed XML.</summary>
    public RecordedEditorCriterion(bool electronicForm, IReadOnlyList<int> employees, bool requireEmployeeRecord = false)
    {
        ElectronicForm = electronicForm; Employees = new DocumentIdsCriterion(employees).Ids;
        RequireEmployeeRecord = requireEmployeeRecord;
    }
}

/// <summary>Inclusive native-currency Money1 range on an authorized electronic form; no currency conversion.</summary>
public sealed class FormAmountCriterion : DocumentCriterion
{
    /// <summary>Inclusive lower amount, or no lower restriction.</summary>
    public decimal? Minimum { get; }
    /// <summary>Inclusive upper amount, or no upper restriction.</summary>
    public decimal? Maximum { get; }
    /// <summary>Requires at least one bound; reversed intervals deliberately match nothing.</summary>
    public FormAmountCriterion(decimal? minimum, decimal? maximum)
    {
        if (minimum is null && maximum is null) throw new ArgumentException("An amount bound is required.");
        const decimal moneyLimit = 922337203685477.5807m;
        if (minimum > moneyLimit || minimum < -922337203685477.5808m || maximum > moneyLimit || maximum < -922337203685477.5808m)
            throw new ArgumentOutOfRangeException(nameof(minimum), "Amount is outside the stored money range.");
        Minimum = minimum; Maximum = maximum;
    }
}

/// <summary>Payment date matches only document types declaring the payment field, preserving legacy Date2 mapping.</summary>
public sealed class PaymentDateCriterion : DocumentCriterion
{
    /// <summary>Half-open calendar interval. A missing-date predicate is not supported by this legacy option.</summary>
    public DocumentDateCriterion Bounds { get; }
    /// <summary>Captures nonempty date bounds without infrastructure metadata.</summary>
    public PaymentDateCriterion(DocumentDateCriterion bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        if (bounds.Missing) throw new ArgumentException("Payment date requires a date bound.", nameof(bounds));
        Bounds = bounds;
    }
}

/// <summary>Finds a document linked from an authorized contract with any requested recorded curator.</summary>
/// <remarks>Providers resolve the legacy contract-family root; empty means any non-null curator, including zero.</remarks>
public sealed class ContractCuratorCriterion : DocumentCriterion
{
    /// <summary>Any listed curator may match; empty means any recorded curator.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Captures an optional immutable employee list.</summary>
    public ContractCuratorCriterion(IReadOnlyList<int>? employees = null) =>
        Employees = employees is { Count: > 0 } ? new DocumentIdsCriterion(employees).Ids : Array.Empty<int>();
}

/// <summary>Document type is marked as an accounting document or accounting reference.</summary>
public sealed class AccountingDocumentCriterion : DocumentCriterion { }

/// <summary>Presence or absence of type-zero posting parameters in either document or contract posting records.</summary>
public sealed class AccountingPostingCriterion : DocumentCriterion
{
    /// <summary>True requires a posting record; false requires absence using the identical filters.</summary>
    public bool Posted { get; }
    /// <summary>Optional accounting-entity identity; zero remains an explicit legacy value rather than any entity.</summary>
    public int? AccountingId { get; }
    /// <summary>Captures posting semantics without depending on an external accounting catalog.</summary>
    public AccountingPostingCriterion(bool posted, int? accountingId = null)
    {
        if (accountingId is < 0) throw new ArgumentOutOfRangeException(nameof(accountingId));
        Posted = posted; AccountingId = accountingId;
    }
}

/// <summary>How a document participates in a financial operation.</summary>
public enum FinancialDocumentRole
{
    /// <summary>Either basis or confirmation, excluding unrelated contract/application roles.</summary>
    Either,
    /// <summary>The document is the financial operation's basis.</summary>
    Basis,
    /// <summary>The document confirms the financial operation.</summary>
    Confirmation
}

/// <summary>One financial-operation predicate; separate legacy options remain independent existential predicates.</summary>
/// <remarks>For example, a type condition and a date condition may match different transactions, as in legacy.
/// Do not turn these into a same-transaction group without recording a new intentional divergence.</remarks>
public sealed class FinancialOperationCriterion : DocumentCriterion
{
    /// <summary>Participation role being filtered.</summary>
    public FinancialDocumentRole Role { get; }
    /// <summary>Presence or its exact negation.</summary>
    public bool Exists { get; }
    /// <summary>Optional explicit operation type; an empty legacy value means any type.</summary>
    public int? TypeId { get; }
    /// <summary>Optional financial-operation date; absent bounds differ from an absent date condition.</summary>
    public DocumentDateCriterion? Date { get; }
    /// <summary>Captures one independent predicate, retaining legacy role and date semantics.</summary>
    public FinancialOperationCriterion(FinancialDocumentRole role = FinancialDocumentRole.Either,
        bool exists = true, int? typeId = null, DocumentDateCriterion? date = null)
    {
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        if (typeId is < 0) throw new ArgumentOutOfRangeException(nameof(typeId));
        if (date?.Missing == true) throw new ArgumentException("Operation date requires a date bound.", nameof(date));
        Role = role; Exists = exists; TypeId = typeId; Date = date;
    }
}
