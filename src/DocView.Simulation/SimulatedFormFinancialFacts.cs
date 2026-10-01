using DocView.Domain;

namespace DocView.Simulation;

/// <summary>One authorized electronic form's search-only facts, including whether its type declares the payment field.</summary>
public sealed record SimulatedFormSearchData(int Editor, bool EditorExists, decimal? Money1,
    bool DeclaresPaymentDate, DateTime? PaymentDate);

/// <summary>One authorized financial operation's participation in the candidate document.</summary>
public sealed record SimulatedFinancialOperation(int TypeId, DateTime? Date, bool Basis, bool Confirmation);

/// <summary>Owned facts for form/accounting/financial predicates, not a simulator for accounting-server integration.</summary>
/// <remarks>Used by B08 synthetic searches. Collections are copied; contract curators represent authorized
/// basis contracts already resolved to the legacy family. Posting IDs include only type-zero entries from both sources.</remarks>
public sealed class SimulatedFormFinancialFacts
{
    private readonly int documentEditor;
    private readonly bool documentEditorExists;
    private readonly SimulatedFormSearchData[] forms;
    private readonly int?[] contractCurators;
    private readonly bool accountingDocument;
    private readonly int[] postingAccountingIds;
    private readonly SimulatedFinancialOperation[] operations;

    /// <summary>Captures explicitly supplied fixture facts; absence means no form, contract, posting or financial operation.</summary>
    public SimulatedFormFinancialFacts(int documentEditor, bool documentEditorExists = true,
        IEnumerable<SimulatedFormSearchData>? forms = null, IEnumerable<int?>? contractCurators = null,
        bool accountingDocument = false, IEnumerable<int>? postingAccountingIds = null,
        IEnumerable<SimulatedFinancialOperation>? operations = null)
    {
        this.documentEditor = documentEditor; this.documentEditorExists = documentEditorExists;
        this.forms = (forms ?? []).ToArray(); this.contractCurators = (contractCurators ?? []).ToArray();
        this.accountingDocument = accountingDocument; this.postingAccountingIds = (postingAccountingIds ?? []).ToArray();
        this.operations = (operations ?? []).ToArray();
    }

    /// <summary>Evaluates one independent predicate; owns no resources and performs no I/O.</summary>
    internal bool Matches(DocumentCriterion criterion)
    {
        static bool DateMatches(DateTime? value, DocumentDateCriterion date) => date.Missing ? value is null : value.HasValue &&
            (date.From is null || value >= date.From) && (date.Until is null || value < date.Until);
        return criterion switch
        {
            RecordedEditorCriterion { ElectronicForm: false } editor => editor.Employees.Contains(documentEditor) && (!editor.RequireEmployeeRecord || documentEditorExists),
            RecordedEditorCriterion editor => forms.Any(form => editor.Employees.Contains(form.Editor) && (!editor.RequireEmployeeRecord || form.EditorExists)),
            FormAmountCriterion amount => forms.Any(form => form.Money1.HasValue && (amount.Minimum is null || form.Money1 >= amount.Minimum) && (amount.Maximum is null || form.Money1 <= amount.Maximum)),
            PaymentDateCriterion payment => forms.Any(form => form.DeclaresPaymentDate && DateMatches(form.PaymentDate, payment.Bounds)),
            ContractCuratorCriterion curator => contractCurators.Any(id => id.HasValue && (curator.Employees.Count == 0 || curator.Employees.Contains(id.Value))),
            AccountingDocumentCriterion => accountingDocument,
            AccountingPostingCriterion posting => postingAccountingIds.Any(id => posting.AccountingId is null || id == posting.AccountingId) == posting.Posted,
            FinancialOperationCriterion operation => operations.Any(row =>
                (operation.Role switch { FinancialDocumentRole.Basis => row.Basis, FinancialDocumentRole.Confirmation => row.Confirmation, _ => row.Basis || row.Confirmation }) &&
                (operation.TypeId is null || row.TypeId == operation.TypeId) && (operation.Date is null || DateMatches(row.Date, operation.Date))) == operation.Exists,
            _ => throw new ArgumentException("Unsupported form/financial fixture predicate.", nameof(criterion))
        };
    }
}
