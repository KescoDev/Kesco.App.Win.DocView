using DocView.Domain;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentContentSurface
{
    internal event EventHandler? OverlayReadinessChanged;
    private bool overlayWasBusy;
    private object? overlayEditor;
    private DocumentSignatureScope? observedOverlayScope;
    private object? declinedOverlayEditor;
    private string overlayStatus = "";
    private bool overlayRefreshFailed;
    internal bool OverlayGuardInProgress { get; private set; }
    internal bool OverlayAutoRetry => declinedOverlayEditor is null && !overlayRefreshFailed;
    internal void RetainFailedOverlay()
    { overlayRefreshFailed = true; overlayStatus = "Подпись изменена. Просмотр не обновлён; повторите обновление после завершения загрузки."; Render(); }
    internal Func<DocumentSignatureScope, CancellationToken, Task<bool>>? OverlayRefresher { get; set; }
    internal bool OverlayMatchesDocument(int documentId) => preview.ContentDocumentId == documentId;
    internal DocView.Domain.DocumentReadContext? OverlayOrigin => preview.ContentContext;
    internal DocumentSignatureScope? CurrentOverlayScope => !closing && preview.ContentContext is { } context && preview.SelectedImage is { } image
        ? new(context, image.DocumentId, image.ImageId) : null;
    internal bool OverlayBusy => closing || preview.IsBusy || preview.IsContentBusy || preview.IsTransitionBusy || preview.IsDetailPending || InlineEditor?.IsBusy == true;
    private void ObserveOverlayReadiness()
    {
        var scope = CurrentOverlayScope; bool busy = OverlayBusy; object? editor = InlineEditor?.Editor;
        if (scope == observedOverlayScope && busy == overlayWasBusy && ReferenceEquals(editor, overlayEditor)) return;
        if (scope != observedOverlayScope || overlayWasBusy && !busy) overlayRefreshFailed = false;
        observedOverlayScope = scope; overlayWasBusy = busy; overlayEditor = editor;
        if (scope is null || !ReferenceEquals(editor, declinedOverlayEditor)) { declinedOverlayEditor = null; overlayStatus = ""; }
        OverlayReadinessChanged?.Invoke(this, EventArgs.Empty);
    }
    // The queue owns retries. A declined draft review retains the receipt; navigation never repeats Remove.
    internal async Task<bool> RefreshSignatureOverlayAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        if (OverlayBusy || CurrentOverlayScope != scope) return false;
        if (declinedOverlayEditor is not null && ReferenceEquals(declinedOverlayEditor, InlineEditor?.Editor)) return false;
        if (InlineEditor is { Editor: not null } pane)
        {
            OverlayGuardInProgress = true;
            try
            {
                if (!await pane.PrepareNavigationAsync(token))
                { declinedOverlayEditor = pane.Editor; overlayStatus = "Подпись изменена. Обновление просмотра отложено до завершения работы с черновиком."; Render(); return false; }
            }
            finally { OverlayGuardInProgress = false; }
        }
        if (OverlayBusy || CurrentOverlayScope != scope) return false;
        CaptureScroll();
        using var route = viewerWait.Route();
        bool updated = await (OverlayRefresher?.Invoke(scope, token) ?? preview.RefreshOverlaysAsync(scope, token));
        overlayRefreshFailed = !updated;
        if (!updated && CurrentOverlayScope == scope)
            overlayStatus = "Подпись изменена. Просмотр не обновлён; повторите обновление после завершения загрузки.";
        else if (updated) overlayStatus = "";
        Render();
        return updated;
    }
}
