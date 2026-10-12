using System.Windows;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Desktop composition and finite editor-view admission; portable host retains all draft decisions.</summary>
internal sealed partial class DocumentEditingRuntime
{
    private readonly Dictionary<DocumentEditingOwnerKey, DocumentEditorWindow> windows = [];
    private readonly Dictionary<DocumentEditingOwnerKey, Task> opening = [];
    private DocumentEditingHostService? host;
    private Window? applicationOwner;
    private Func<SelectedImageFileObserver?>? fileObserver;
    private bool reviewingShutdown;
    private Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task>? nativeSaveAs;
    private Func<Window, DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave;
    /// <summary>Binds the native fragment/SavePart route without replacing the ordinary SaveAs contract.</summary>
    internal void ConfigureNativeSelectionSave(Func<Window, DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task> save) => nativeSelectionSave = save;
    /// <summary>Typed view handoff; the view captures metadata before its owned chooser and retains its cancellation/close lifetime.</summary>
    internal Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task>? CreateSelectionSaveAction(Window owner) =>
        nativeSelectionSave is null ? null : (editor, capture, selection, token) => nativeSelectionSave(owner, editor, capture, selection, token);
    private Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task>? nativeDownload;
    private Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task>? nativeEditorMail, nativeEditorPrint;
    /// <summary>Binds immutable edited Email/Print consumers without changing dirty draft decisions or host ownership.</summary>
    internal void ConfigureNativeEditorMail(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> mail) => nativeEditorMail = mail;
    internal void ConfigureNativeEditorPrint(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> print) => nativeEditorPrint = print;
    /// <summary>Binds captured current-editor output to independent native Download authority and audit.</summary>
    internal void ConfigureNativeDownload(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> download) => nativeDownload = download;
    /// <summary>Binds native SaveAs to the existing shared draft/provider; in-place replacement is a distinct capability.</summary>
    internal void ConfigureNativeSaveAs(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> save) => nativeSaveAs = save;
    internal event EventHandler? ViewsChanged;
    /// <summary>Bounded captured origins for notification subscriptions; they never grant present access.</summary>
    internal IEnumerable<DocumentEditingOwnerKey> ViewKeys => windows.Keys.Concat(opening.Keys).Concat(embedded.Keys.Select(model => model.Key))
        .Concat(panes.Select(pane => pane.OpeningKey).OfType<DocumentEditingOwnerKey>()).Distinct();

    /// <summary>Registers borrowed desktop context without starting the host before Dispatcher synchronization is installed.</summary>
    internal void ConfigureDesktop(Window owner, Func<SelectedImageFileObserver?> fileObserver)
    { applicationOwner = owner; this.fileObserver = fileObserver; }
    /// <summary>One portable entry belongs to each readonly surface; opened editor windows belong to the runtime.</summary>
    internal DocumentEditorEntryViewModel CreateEntry(PreviewViewModel preview, Window owner) =>
        new(preview, (key, token) => OpenAsync(key, owner, token), logging.CreateLogger<DocumentEditorEntryViewModel>());
    /// <summary>Readonly sign buttons consult the same shared host rather than bypassing another window's draft.</summary>
    internal ISignatureDocumentPreparation CreateSignaturePreparation(PreviewViewModel preview) =>
        new EditorAwareSignaturePreparation(preview, PrepareScopeSignatureAsync);
    private Task<EditingHostDecision> PrepareScopeSignatureAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (reviewingShutdown || disposed || opening.Keys.Concat(panes.Select(pane => pane.OpeningKey).OfType<DocumentEditingOwnerKey>()).Any(key => key.Image.DocumentId == scope.DocumentId &&
            (scope.ImageId is null || key.Image.ImageId == scope.ImageId)))
            return Task.FromResult(new EditingHostDecision(false, "Сначала завершите открытие или закрытие редактора."));
        return host is null ? Task.FromResult(new EditingHostDecision(true)) : host.PrepareScopeSignatureAsync(scope, token);
    }
    private void VerifyDesktop()
    {
        if (applicationOwner is null) throw new InvalidOperationException("Editor desktop is not configured.");
        applicationOwner.Dispatcher.VerifyAccess();
    }
    private DocumentEditingHostService Host
    {
        get
        {
            VerifyDesktop();
            if (SynchronizationContext.Current is not DispatcherSynchronizationContext)
                throw new InvalidOperationException("Editor host requires the running desktop context.");
            return host ??= new(Owners, new EditingDraftInteraction(applicationOwner!.Dispatcher,
                review => review.Key is { } key && windows.GetValueOrDefault(key) is { IsVisible: true } editor ? editor : applicationOwner),
                logging.CreateLogger<DocumentEditingHostService>());
        }
    }
    /// <summary>Opens/deduplicates the exact captured image, without borrowing another origin or source revision.</summary>
    /// <remarks>Caller owns the finite open task. Repeated requests join a runtime-owned admitted opening;
    /// cancelling a joining caller does not orphan the original task. At most8 openings/windows are admitted.
    /// Native copy/access work belongs to the host/provider, and readonly navigation remains independent.</remarks>
    internal async Task OpenAsync(DocumentEditingOwnerKey key, Window owner, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (reviewingShutdown || disposed) throw new InvalidOperationException("Editor runtime is closing.");
        if (windows.TryGetValue(key, out var displayed))
        {
            if (!displayed.ViewModel.IsClosed) { Activate(displayed); return; }
            await displayed.CloseOwnedAsync();
        }
        if (opening.TryGetValue(key, out var pending))
        { await pending.WaitAsync(token); if (windows.TryGetValue(key, out displayed)) Activate(displayed); return; }
        if (windows.Count + opening.Count + embedded.Count + panes.Count(pane => pane.OpeningKey is not null) >= DocumentEditingOwnerRegistry.MaximumOwners)
            throw new DocumentContentException("Достигнут предел открытых редакторов.");
        var operation = OpenCoreAsync(key, owner, token); opening.Add(key, operation); ViewsChanged?.Invoke(this, EventArgs.Empty);
        try { await operation; }
        finally { opening.Remove(key); ViewsChanged?.Invoke(this, EventArgs.Empty); }
    }
    private async Task OpenCoreAsync(DocumentEditingOwnerKey key, Window owner, CancellationToken token)
    {
        var lease = await Host.AcquireAsync(key, token); DocumentEditorViewModel? model = null;
        DocumentEditorWindow? window = null;
        SelectedImageFileObserver? observer = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (reviewingShutdown) throw new OperationCanceledException(token);
            model = new(lease, logging.CreateLogger<DocumentEditorViewModel>()); observer = fileObserver?.Invoke();
            // A readonly child may close while this independent captured draft is still open.
            // Owning by the application avoids WPF forcibly closing a dirty editor with that readonly child.
            window = new DocumentEditorWindow(model, logging, observer, artifacts.RegisterImport,
                editor => new EditorAnnotationGroupsViewModel(editor, authors, logging.CreateLogger<EditorAnnotationGroupsViewModel>()), physicalDisplay,
                nativeSaveAs is null ? null : (editor, selected, ct) => nativeSaveAs(window ?? applicationOwner!, editor, selected, ct),
                nativeDownload is null ? null : (editor, selected, ct) => nativeDownload(window ?? applicationOwner!, editor, selected, ct),
                nativeEditorMail is null ? null : (editor, selected, ct) => nativeEditorMail(window ?? applicationOwner!, editor, selected, ct),
                nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(window ?? applicationOwner!, editor, selected, ct),
                nativeSelectionSave is null ? null : (editor, capture, selection, ct) => nativeSelectionSave(window ?? applicationOwner!, editor, capture, selection, ct),
                stampMaintenance is null ? null : (editor, capture, crop, ct) => OpenStampMaintenanceAsync(window ?? applicationOwner!, editor, capture, crop, ct))
            { Owner = applicationOwner };
            windows.Add(key, window);
            window.Closed += (_, _) => { windows.Remove(key); ViewsChanged?.Invoke(this, EventArgs.Empty); };
            window.Show(); ViewsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            windows.Remove(key);
            if (window is not null) await window.AbortOpeningAsync();
            else
            {
                if (observer is not null) await observer.DisposeAsync();
                if (model is not null) await model.DisposeAsync(); else await lease.DisposeAsync();
            }
            throw;
        }
    }
    private static void Activate(Window window)
    { if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate(); }

    /// <summary>Reviews all common drafts before main-window teardown; Cancel restores editable windows/resources.</summary>
    internal async Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token)
    {
        VerifyDesktop(); if (reviewingShutdown) return new(false, "Закрытие редакторов уже выполняется.");
        reviewingShutdown = true; bool approved = false;
        try
        {
            foreach (var pane in panes) pane.SetSuspended(true);
            await Task.WhenAll(panes.Select(pane => pane.DrainOpeningAsync()));
            try { await Task.WhenAll(opening.Values.ToArray()).WaitAsync(token); }
            catch (Exception failure) when (!token.IsCancellationRequested)
            { logging.CreateLogger<DocumentEditingRuntime>().LogWarning("Editor opening ended during shutdown with {ExceptionType}", failure.GetType().Name); }
            token.ThrowIfCancellationRequested();
            foreach (var window in windows.Values) window.IsEnabled = false;
            var decision = host is null ? new EditingHostDecision(true) : await host.PrepareShutdownAsync(token);
            if (!decision.Allowed) return decision;
            foreach (var window in windows.Values.ToArray()) await window.CloseOwnedAsync();
            approved = true;
            return decision;
        }
        finally
        {
            // Accepted shutdown keeps admission closed while the main window tears down other still-visible children.
            if (!approved) { reviewingShutdown = false; foreach (var pane in panes) pane.SetSuspended(false); foreach (var window in windows.Values) window.IsEnabled = true; }
        }
    }

    /// <summary>Existing root notification queue calls this sequentially; hints invalidate, never authorize a draft.</summary>
    internal async Task ReconcileAsync(NotificationBatch batch, CancellationToken token)
    {
        VerifyDesktop(); if (reviewingShutdown || disposed) return;
        foreach (var model in windows.Values.Select(window => window.ViewModel).Concat(embedded.Keys).ToArray())
        {
            var key = model.Key;
            var dependencies = DocumentNotificationDependencies.For(key.Origin, key.Image.DocumentId);
            if (batch.RequiresReconciliation || batch.Notifications.Any(value => value.DocumentId == 0 || dependencies.Contains(value.DocumentId)))
                await model.RevalidateAsync(token, refreshThumbnails: batch.RequiresReconciliation ||
                    batch.Notifications.Any(value => value.Kind == DatabaseNotificationKind.Document &&
                        (value.DocumentId == 0 || dependencies.Contains(value.DocumentId))));
        }
    }
}
