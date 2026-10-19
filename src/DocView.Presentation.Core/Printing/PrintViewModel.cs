using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Captured print settings/preview owner; Submitted is displayed separately from physical printing.</summary>
public sealed class PrintViewModel(PrintWorkflow workflow, PrintRequest initial,
    Func<DeliveryReceipt, CancellationToken, Task<DocumentSaveResult>>? returnToDocument = null,
    IPrinterCatalog? printers = null) : OwnedFeatureViewModel
{
    private PrintRequest? captured;
    /// <summary>Actual lazy queue enumeration; no synthetic printer is inserted when native configuration is unavailable.</summary>
    public System.Collections.Immutable.ImmutableArray<string> PrinterChoices { get; private set; } = [];
    /// <summary>True only when composition supplies the isolated native catalog.</summary>
    public bool CanListPrinters => printers is not null && CanSubmit;
    /// <summary>Explicit driver read; bounded process ownership is provided by the catalog.</summary>
    public Task LoadPrintersAsync() => printers is null ? Task.CompletedTask : RunAsync(async token =>
    { PrinterChoices = await printers.ListAsync(token); Status = "Список принтеров загружен."; });
    /// <summary>A draft may submit after a known refusal with completed cleanup; uncertain jobs retain their capture.</summary>
    public bool CanSubmit => !IsBusy && captured is null;
    /// <summary>Only a captured unknown job can be reconciled.</summary>
    public bool CanReconcile => !IsBusy && captured is not null && Receipt?.State == DeliveryState.Unknown;
    /// <summary>Confirmed submission and completed cleanup permit an explicit Reprint action.</summary>
    public bool CanReprint => !IsBusy && Receipt is { State: DeliveryState.Accepted } receipt && receipt.Issue != DeliveryIssue.CleanupFailed;
    private PrintRequest draft = initial;
    /// <summary>Immutable settings draft replaced by the view before submit; every change invalidates the old preview.</summary>
    public PrintRequest Draft
    {
        get => draft;
        set { if (draft == value) return; draft = value; Preview = null; Changed(); }
    }
    /// <summary>Local printer choice; actual available-device validation remains at preparation.</summary>
    public string Printer { get => Draft.Printer; set => Draft = Draft with { Printer = value }; }
    /// <summary>Local copies draft, validated by the print request before any driver call.</summary>
    public short Copies { get => Draft.Copies; set => Draft = Draft with { Copies = value }; }
    /// <summary>Local physical scale choice, retained exactly through captured submission.</summary>
    public PrintScale Scale { get => Draft.Scale; set => Draft = Draft with { Scale = value }; }
    /// <summary>Local orientation choice, independent of automatic driver defaults.</summary>
    public PrintOrientation Orientation { get => Draft.Orientation; set => Draft = Draft with { Orientation = value }; }
    /// <summary>Explicit annotation visibility; captured group filtering remains in the immutable request.</summary>
    public bool ShowAnnotations { get => Draft.ShowAnnotations; set => Draft = Draft with { ShowAnnotations = value }; }
    /// <summary>Explicit left margin in millimetres; validation remains at submission.</summary>
    public double LeftMargin { get => Draft.Margins.Left; set => Draft = Draft with { Margins = Draft.Margins with { Left = value } }; }
    /// <summary>Explicit top margin in millimetres.</summary>
    public double TopMargin { get => Draft.Margins.Top; set => Draft = Draft with { Margins = Draft.Margins with { Top = value } }; }
    /// <summary>Explicit right margin in millimetres.</summary>
    public double RightMargin { get => Draft.Margins.Right; set => Draft = Draft with { Margins = Draft.Margins with { Right = value } }; }
    /// <summary>Explicit bottom margin in millimetres.</summary>
    public double BottomMargin { get => Draft.Margins.Bottom; set => Draft = Draft with { Margins = Draft.Margins with { Bottom = value } }; }
    /// <summary>Owns exactly one bounded lazy preview frame until replacement or window close.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Only an explicitly configured inspected UDC-to-B13 bridge enables Return.</summary>
    public bool CanReturn => returnToDocument is not null;
    /// <summary>Actual B13 receipt; unconfirmed image IDs cannot authorize a document refresh.</summary>
    public DocumentSaveResult? ReturnResult { get; private set; }
    /// <summary>Uses the captured accepted job and B's inspected callback bridge, never the active document or filename alone.</summary>
    public Task ReturnAsync()
    {
        var receipt = Receipt;
        if (returnToDocument is null || receipt?.State != DeliveryState.Accepted) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            ReturnResult = await returnToDocument(receipt, token);
            Status = ReturnResult.CanCheckpointNativeSource ? "Результат сохранён в архиве." :
                ReturnResult.IsComplete && ReturnResult.Backend == DocumentSaveBackend.SimulatorArchive ? "Результат сохранён в симуляторе." : "Сохранение возврата не подтверждено.";
        });
    }
    /// <summary>Loads one selected page only, replacing the old bounded frame after successful rendering.</summary>
    public Task PreviewAsync(Guid pageId)
    {
        var request = Draft;
        return RunAsync(async token =>
        {
            var next = await workflow.PreviewAsync(request, pageId, token);
            token.ThrowIfCancellationRequested();
            if (Draft != request) return;
            Preview = next; Status = "Предпросмотр подготовлен.";
        });
    }
    /// <summary>Creates one explicit print intent; repeat buttons cannot submit a second spooler job.</summary>
    public Task SubmitAsync()
    {
        if (!CanSubmit) return Task.CompletedTask;
        captured = Draft with { IntentId = Guid.NewGuid() };
        var request = captured;
        return RunAsync(async token =>
        {
            var result = await workflow.SubmitAsync(request, token);
            if (result.State == DeliveryState.NotStarted && result.Issue != DeliveryIssue.CleanupFailed) captured = null;
            Display(result, "Задание передано принтеру. Физическая печать не подтверждена.");
        });
    }
    /// <summary>Queries only the existing intent/job after an uncertain submission.</summary>
    public Task ReconcileAsync() => !CanReconcile || captured is null ? Task.CompletedTask : RunAsync(async token =>
        Display(await workflow.ReconcileAsync(captured.IntentId, captured.ActorId, token), "Задание передано принтеру. Физическая печать не подтверждена."));
    /// <summary>Explicit cancel of an observed spooler job; acknowledgement is not proof that no sheet was printed.</summary>
    public Task CancelJobAsync()
    {
        var receipt = Receipt;
        if (receipt?.State != DeliveryState.Accepted) return Task.CompletedTask;
        return RunAsync(async token => Status = await workflow.CancelJobAsync(receipt, token)
            ? "Запрос отмены передан принтеру. Часть страниц могла быть напечатана."
            : "Отмена задания не подтверждена.");
    }
    /// <summary>Explicit resource-only recovery preserves the actual job receipt and never invokes submit.</summary>
    public Task RetryCleanupAsync()
    {
        var receipt = Receipt;
        if (receipt?.Issue != DeliveryIssue.CleanupFailed) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            if (!await workflow.RetryCleanupAsync(token)) return;
            Receipt = receipt with
            {
                Issue = receipt.State == DeliveryState.Accepted ? DeliveryIssue.None :
                receipt.State == DeliveryState.Unknown ? DeliveryIssue.Unconfirmed : DeliveryIssue.Unavailable
            };
            if (receipt.State == DeliveryState.NotStarted) captured = null;
            Status = "Ресурсы освобождены. Исход задания не изменён.";
        });
    }
    /// <summary>Explicit Reprint creates a new action only after a confirmed previous submission, never an unknown one.</summary>
    public void BeginReprint()
    { if (!CanReprint) return; captured = null; Receipt = null; ReturnResult = null; Status = "Новое задание повторной печати."; Changed(); }
    /// <summary>Drains action work and releases the frame reference before the owning window closes.</summary>
    public override async ValueTask DisposeAsync()
    { await base.DisposeAsync(); Preview = null; }
}
