using DocView.Application;
using DocView.Domain;
using System.Windows;
using Microsoft.Extensions.Logging;
using DocView.Presentation.Core;
using DocView.Infrastructure;
using System.ComponentModel;

namespace DocView.Presentation.Wpf;

/// <summary>Ограниченные собственные окна документов и их маршрутизация через существующую корневую очередь уведомлений.</summary>
internal sealed partial class MainWindow
{
    private readonly Dictionary<DocumentSessionKey, DocumentWindow> documentWindows = [];
    private readonly Dictionary<SearchDocumentPickerWindow, PickerRegistration> documentPickers = [];
    private Func<Action<DatabaseNotification>, SelectedImageFileObserver>? documentFileObserverFactory;
    private readonly Func<DocumentReadContext, int, Action<DatabaseNotification>, DocumentWindow>? documentWindowFactory;
    private bool deferredRootRefresh;
    private bool ActiveDocumentChild => documentWindows.Values.Any(x => (x.IsActive || x.HasMenuAction61) && x.WindowState != WindowState.Minimized)
        || documentPickers.Keys.Any(x => x.IsActive && x.WindowState != WindowState.Minimized);
    private bool RootCanReconcile => archiveLoaded && IsActive && WindowState != WindowState.Minimized && !closing
        && folderViewModel.ActiveEditor is null && catalogDialog is null && workWindow is null && history?.IsBusy != true && model.ReadMarks?.IsBusy != true;

    /// <summary>Открывает только зафиксированный источник; повтор ключа сохраняет видимую область, другая область её не заменяет.</summary>
    internal Task OpenDocumentAsync(DocumentReadContext context, int id, CancellationToken token = default)
    {
        Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (closing || documentWindowFactory is null) return Task.CompletedTask;
        var key = new DocumentSessionKey(context, id);
        if (documentWindows.TryGetValue(key, out var previous))
        { previous.TraceClose("RegistryReuse"); if (previous.WindowState == WindowState.Minimized) previous.WindowState = WindowState.Normal; previous.Activate(); return Task.CompletedTask; }
        if (documentWindows.Count + documentPickers.Count >= 7) throw new DocumentContentException("Закройте одно из отдельных окон документов или выбора документа.");
        var window = documentWindowFactory(context, id, hint => notifications.Publish(hint)); window.Owner = this; documentWindows.Add(key, window);
        window.SetMessageDisplayActor(shell.OwnEmployeeId);
        window.OverlaySurface.OverlayReadinessChanged += OverlayReadinessChanged;
        window.Activated += (_, _) => { if (!closing) UpdateState(); }; window.Deactivated += (_, _) => { if (!closing) UpdateState(); };
        window.Closed += async (_, _) =>
        {
            documentWindows.Remove(key); UpdateDocumentSubscriptions();
            window.OverlaySurface.OverlayReadinessChanged -= OverlayReadinessChanged;
            window.TraceClose("RegistryRemoved");
            try { await window.CloseOwnedAsync(); } catch (Exception error) { logger.LogWarning("Owned document cleanup failed: {ExceptionType}", error.GetType().Name); }
            if (!closing) UpdateState();
        };
        try { ConfigureDocumentMenu61(window); window.Show(); UpdateDocumentSubscriptions(); }
        catch { documentWindows.Remove(key); window.Close(); throw; }
        return Task.CompletedTask;
    }
    private Task OpenCurrentDocumentAsync() => workspace.ReadContext is { } context && workspace.Details is { } document
        ? OpenDocumentAsync(context, document.DocumentId) : Task.CompletedTask;

    /// <summary>Регистрирует выбор только для чтения в той же очереди владельца с сохранением точных зависимостей опоры и цели.</summary>
    internal IAsyncDisposable RegisterDocumentPicker(SearchDocumentPickerWindow view, SearchDocumentPickerSurface surface)
    {
        Dispatcher.VerifyAccess(); if (closing) throw new OperationCanceledException();
        if (documentWindows.Count + documentPickers.Count >= 7) throw new DocumentContentException("Закройте одно из отдельных окон документов или выбора документа.");
        var registration = new PickerRegistration(this, view, surface, documentFileObserverFactory?.Invoke(hint => notifications.Publish(hint)));
        documentPickers.Add(view, registration); registration.Attach(); UpdateDocumentSubscriptions(); return registration;
    }
    /// <summary>Устраняет дубликаты только зависимостей устаревания; общий идентификатор не объединяет полномочия и состояние представления.</summary>
    private void UpdateDocumentSubscriptions()
    {
        var ids = documentWindows.Keys.SelectMany(x => DocumentNotificationDependencies.For(x.Context, x.DocumentId))
            .Concat(documentPickers.Values.SelectMany(x => x.Dependencies))
            .Concat(editingResources is DocumentEditingRuntime editors ? editors.ViewKeys.SelectMany(key => DocumentNotificationDependencies.For(key.Origin, key.Image.DocumentId)) : [])
            .Concat(workspace.ReadContext is { } origin && workspace.Details is { } current
                ? DocumentNotificationDependencies.For(origin, current.DocumentId).Where(x => x != current.DocumentId) : [])
            .Distinct().Order().ToArray();
        subscriptions?.SelectAdditionalDocuments(ids);
    }

    /// <summary>Одна очередь обновляет корень и детей. Правка корня остаётся приостановленной, пока активные дети только для чтения могут сверяться.</summary>
    private async Task ReconcileDocumentViewsAsync(NotificationBatch batch, CancellationToken token)
    {
        if (closing) return;
        applyingOverlays = true;
        CaptureOverlayReceipts(batch);
        try
        {
        if (!batch.RequiresReconciliation && batch.Notifications.Count > 0 && batch.Notifications.All(x => x.Kind == DatabaseNotificationKind.Document && x.SignatureOverlay is not null))
        { await ApplyOverlayReceiptsAsync(token); return; }
        using var route = listWait?.Route();
        if (editingResources is DocumentEditingRuntime editors) await editors.ReconcileAsync(batch, token);
        if (batch.RequiresReconciliation) copyEvents?.Publish(0);
        else foreach (int id in batch.Notifications.Select(x => x.DocumentId).Distinct()) copyEvents?.Publish(id);
        if (RootCanReconcile && !workspace.IsBusy && !workspace.IsCardBusy)
        { deferredRootRefresh = false; await workspace.ReconcileExternalAsync(batch, token); }
        else deferredRootRefresh = true;
        foreach (var child in documentWindows.Values.ToArray())
        {
            token.ThrowIfCancellationRequested();
            var dependencies = DocumentNotificationDependencies.For(child.SessionKey.Context, child.SessionKey.DocumentId);
            if (batch.RequiresReconciliation || batch.Notifications.Any(x => dependencies.Contains(x.DocumentId) || x.DocumentId == 0))
                await child.RefreshAsync(token);
        }
        foreach (var picker in documentPickers.Values.ToArray())
        {
            token.ThrowIfCancellationRequested();
            if (batch.RequiresReconciliation || batch.Notifications.Any(x => x.DocumentId == 0 || picker.Dependencies.Contains(x.DocumentId)))
                await picker.Surface.RefreshPreviewAsync(token);
        }
        await ApplyOverlayReceiptsAsync(token);
        }
        finally { applyingOverlays = false; if (!closing) UpdateState(); }
    }
    private void EditingViewsChanged(object? sender, EventArgs args) => UpdateDocumentSubscriptions();

    /// <summary>Подписка в контексте интерфейса во владении представления; файловый поиск использует свой ограниченный рабочий поток и общую очередь уведомлений.</summary>
    private sealed class PickerRegistration(MainWindow owner, SearchDocumentPickerWindow view, SearchDocumentPickerSurface surface,
        SelectedImageFileObserver? files) : IAsyncDisposable
    {
        private bool detached;
        internal SearchDocumentPickerSurface Surface => surface;
        internal IReadOnlyList<int> Dependencies => surface.PreviewContext is { } context && surface.PreviewDocumentId > 0
            ? DocumentNotificationDependencies.For(context, surface.PreviewDocumentId).Concat(surface.AnchorDocumentId > 0 ? [surface.AnchorDocumentId] : []).Distinct().ToArray()
            : surface.AnchorDocumentId > 0 ? [surface.AnchorDocumentId] : [];
        internal void Attach()
        {
            surface.PropertyChanged += Changed; if (surface.Preview is { } preview) preview.PropertyChanged += Changed;
            if (view.OverlaySurface is { } content) content.OverlayReadinessChanged += owner.OverlayReadinessChanged;
            view.Activated += Activity; view.Deactivated += Activity; Changed(null, new(null));
        }
        private void Activity(object? sender, EventArgs args) { if (!owner.closing) owner.UpdateState(); }
        private void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (detached) return; owner.UpdateDocumentSubscriptions();
            if (surface.Preview is { } preview) files?.Select(preview.ContentContext, preview.SelectedImage);
        }
        public async ValueTask DisposeAsync()
        {
            if (detached) return; detached = true; surface.PropertyChanged -= Changed;
            if (surface.Preview is { } preview) preview.PropertyChanged -= Changed; view.Activated -= Activity; view.Deactivated -= Activity;
            owner.documentPickers.Remove(view); owner.UpdateDocumentSubscriptions();
            if (view.OverlaySurface is { } content) content.OverlayReadinessChanged -= owner.OverlayReadinessChanged;
            if (files is not null) await files.DisposeAsync(); if (!owner.closing) owner.UpdateState();
        }
    }
}
