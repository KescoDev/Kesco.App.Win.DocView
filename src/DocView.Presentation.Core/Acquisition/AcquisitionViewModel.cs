using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Lazy incoming-folder list and immutable multi-selection/import owner with a captured target.</summary>
public sealed class AcquisitionViewModel(IIncomingFileSource source, AcquisitionWorkflow workflow, int actorId,
    AcquisitionMode mode, AcquisitionTarget? target, IIncomingPreviewRenderer? renderer = null) : OwnedFeatureViewModel
{
    private ImmutableArray<IncomingFile> selected = [];
    /// <summary>Original ordered sources and target retained until a known outcome explicitly admits a new import.</summary>
    public AcquisitionRequest? CapturedImport { get; private set; }
    /// <summary>Import outcome independent of refresh, preview and current selection.</summary>
    public DeliveryReceipt? ImportReceipt { get; private set; }
    /// <summary>One fresh import may start; reselection cannot replace an unresolved capture.</summary>
    public bool CanImport => !IsBusy && CapturedImport is null && !Selected.IsDefaultOrEmpty;
    /// <summary>Unknown or retained cleanup permits only explicit original-owner recovery, never a repeated import.</summary>
    public bool CanReconcileImport => !IsBusy && ImportReceipt is { } receipt &&
        (receipt.State == DeliveryState.Unknown || receipt.Issue == DeliveryIssue.CleanupFailed);
    /// <summary>Explicit new action is admitted only after a known outcome and completed source cleanup.</summary>
    public bool CanBeginNewImport => !IsBusy && ImportReceipt is { State: DeliveryState.Accepted or DeliveryState.NotStarted } receipt &&
        receipt.Issue != DeliveryIssue.CleanupFailed;
    /// <summary>Current bounded page; preview/import never enumerate the whole directory on the UI thread.</summary>
    public IncomingFilePage? Page { get; private set; }
    /// <summary>Explicit current-page multi-selection; selected file versions remain captured across await.</summary>
    public ImmutableArray<IncomingFile> Selected { get => selected; set { selected = value; Changed(); } }
    /// <summary>Current bounded preview frame, loaded only after exact source readiness and released on selection refresh.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Refreshes a page, clearing stale selection; notification handlers coalesce a refresh without auto-import.</summary>
    public Task RefreshAsync(string? continuation = null) => RunAsync(async token =>
    {
        var page = await source.ListAsync(continuation, token); token.ThrowIfCancellationRequested();
        Page = page; Selected = []; Preview = null; Status = "Файлы: " + page.Items.Length + ".";
    });
    /// <summary>Previews one captured file through the existing isolated renderer port, never opens a UI path.</summary>
    public Task PreviewAsync()
    {
        if (Selected.Length != 1 || renderer is null) return Task.CompletedTask;
        var file = Selected[0];
        return RunAsync(async token =>
        {
            IIncomingFileRead? held = null;
            for (int probe = 0; ; probe++)
            {
                try { held = await source.OpenReadyAsync(file, token); break; }
                catch (DeliveryRefusalException refusal) when (refusal.Issue == DeliveryIssue.Busy && probe < 11)
                { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, 100 * (probe + 1))), token); }
            }
            await using (held)
            {
                var frame = await renderer.RenderAsync(held, 0, token); FeaturePreviewRules.Validate(frame);
                token.ThrowIfCancellationRequested(); Preview = frame; Status = "Предпросмотр подготовлен.";
            }
        });
    }
    /// <summary>Imports the exact selected versions and target through the actual supplied save consumer.</summary>
    public Task ImportAsync()
    {
        if (!CanImport) return Task.CompletedTask;
        var request = CapturedImport = new AcquisitionRequest(Guid.NewGuid(), actorId, mode, target, Selected);
        return RunAsync(async token => ShowImport(await workflow.ImportAsync(request, token)));
    }
    /// <summary>Recovers only the captured intent through the actual B13 consumer; no new sources or save dispatch.</summary>
    public Task ReconcileImportAsync()
    {
        if (!CanReconcileImport || CapturedImport is not { } request) return Task.CompletedTask;
        return RunAsync(async token => ShowImport(await workflow.ReconcileAsync(request, token)));
    }
    /// <summary>Explicitly separates a new import from a completed/refused one; Unknown and retained cleanup stay blocked.</summary>
    public void BeginNewImport()
    {
        if (!CanBeginNewImport) return;
        CapturedImport = null; ImportReceipt = null; Receipt = null; Status = "Выберите файлы для нового приёма."; Changed();
    }
    private void ShowImport(DeliveryReceipt value)
    { ImportReceipt = value; Display(value, "Приём файлов подтверждён владельцем сохранения."); }
    /// <summary>Drains current import and stops this owner's watcher/metadata source; original files remain intact.</summary>
    public override async ValueTask DisposeAsync() { await base.DisposeAsync(); Preview = null; await source.DisposeAsync(); }
}
