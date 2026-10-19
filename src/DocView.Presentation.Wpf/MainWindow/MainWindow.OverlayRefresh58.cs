using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using System.Windows;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    // Kept separately from NotificationQueue: its overflow/full reconciliation may discard typed hints.
    private readonly Dictionary<(int Document, int Image), DocumentSignatureScope> overlayReceipts = [];
    private readonly Dictionary<DocumentContentSurface, DocumentSignatureScope> pendingOverlays = [];
    private bool overlayOverflow, applyingOverlays;
    internal void PublishSignatureOverlay(DocumentSignatureScope scope)
    {
        Dispatcher.VerifyAccess(); if (closing || scope.ImageId is not > 0) return;
        if (overlayReceipts.Count < 256 || overlayReceipts.ContainsKey((scope.DocumentId, scope.ImageId.Value)))
            overlayReceipts[(scope.DocumentId, scope.ImageId.Value)] = scope;
        else overlayOverflow = true;
        notifications.Publish(new(DatabaseNotificationKind.Document, DocumentId: scope.DocumentId) { SignatureOverlay = scope });
    }
    private IEnumerable<(DocumentContentSurface Surface, bool Active, bool Busy)> OverlayViews()
    {
        if (contentSurface is { } root) yield return (root, RootCanReconcile, workspace.IsBusy || workspace.IsCardBusy);
        foreach (var child in documentWindows.Values)
            yield return (child.OverlaySurface, child.IsActive && child.WindowState != WindowState.Minimized, false);
        foreach (var picker in documentPickers)
            if (picker.Key.OverlaySurface is { } surface)
                yield return (surface, picker.Key.IsActive && picker.Key.WindowState != WindowState.Minimized, picker.Value.Surface.IsLoading);
    }
    private void CaptureOverlayReceipts(NotificationBatch batch)
    {
        var scopes = overlayReceipts.Values.Concat(batch.Notifications.Select(x => x.SignatureOverlay).OfType<DocumentSignatureScope>()).ToArray();
        foreach (var view in OverlayViews())
        {
            if (view.Surface.CurrentOverlayScope is { } current && (overlayOverflow || scopes.Any(x => x.DocumentId == current.DocumentId && x.ImageId == current.ImageId)))
                pendingOverlays[view.Surface] = current; // Проверка полномочий всегда использует собственный источник представления.
            else if (view.Surface.OverlayOrigin is { } origin && (view.Busy || view.Surface.OverlayBusy))
                foreach (var scope in scopes.Where(x => view.Surface.OverlayMatchesDocument(x.DocumentId)))
                    pendingOverlays[view.Surface] = scope with { Origin = origin };
        }
        overlayReceipts.Clear(); overlayOverflow = false;
    }
    private void WakeOverlays()
    {
        if (closing || applyingOverlays) return;
        foreach (var view in OverlayViews())
            if (view.Active && !view.Busy && !view.Surface.OverlayBusy && view.Surface.OverlayAutoRetry && pendingOverlays.TryGetValue(view.Surface, out var scope))
                notifications.Publish(new(DatabaseNotificationKind.Document, DocumentId: scope.DocumentId) { SignatureOverlay = scope });
    }
    private void OverlayReadinessChanged(object? sender, EventArgs args) => WakeOverlays();
    private async Task ApplyOverlayReceiptsAsync(CancellationToken token)
    {
        var views = OverlayViews().ToArray();
        foreach (var stale in pendingOverlays.Keys.Where(x => !views.Any(v => ReferenceEquals(v.Surface, x))).ToArray()) pendingOverlays.Remove(stale);
        foreach (var view in views)
        {
            if (!pendingOverlays.TryGetValue(view.Surface, out var scope)) continue;
            if (!view.Active || view.Busy || view.Surface.OverlayBusy) continue;
            if (view.Surface.CurrentOverlayScope != scope) { pendingOverlays.Remove(view.Surface); continue; }
            try { if (await view.Surface.RefreshSignatureOverlayAsync(scope, token)) pendingOverlays.Remove(view.Surface); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) { view.Surface.RetainFailedOverlay(); logger.LogError(error, "Committed signature overlay refresh failed for document {DocumentId}, image {ImageId}; receipt retained", scope.DocumentId, scope.ImageId); }
        }
    }
}
