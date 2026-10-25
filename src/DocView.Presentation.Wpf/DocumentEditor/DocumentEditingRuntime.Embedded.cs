using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Inline main-panel composition borrowing the same host, source observers and shutdown review as editor windows.</summary>
internal sealed partial class DocumentEditingRuntime
{
    private readonly List<DocumentEditorPaneViewModel> panes = [];
    private readonly Dictionary<DocumentEditorViewModel, SelectedImageFileObserver?> embedded = [];

    /// <summary>Creates the main surface's lazy portable pane; the surface owns visual drain and eventual pane disposal.</summary>
    internal DocumentEditorPaneViewModel CreatePane(PreviewViewModel preview, Func<DocumentEditorViewModel, Task> drainVisual)
    {
        var pane = new DocumentEditorPaneViewModel(preview, AcquireEmbeddedAsync, drainVisual, ReleaseEmbeddedAsync,
            logging.CreateLogger<DocumentEditorPaneViewModel>());
        pane.PropertyChanged += PaneChanged; panes.Add(pane); preview.ConfigureTransitionGuard(pane); return pane;
    }
    private void PaneChanged(object? sender, PropertyChangedEventArgs args) => ViewsChanged?.Invoke(this, EventArgs.Empty);
    /// <summary>Uses the ordinary captured entry command, with its finite cancellation, for the main inline pane.</summary>
    internal DocumentEditorEntryViewModel CreatePaneEntry(PreviewViewModel preview, DocumentEditorPaneViewModel pane) =>
        new(preview, pane.OpenAsync, logging.CreateLogger<DocumentEditorEntryViewModel>(), pane);

    /// <summary>Constructs only a View for the already acquired common model; its consumer lifetime belongs to the content surface.</summary>
    internal DocumentEditorSurface CreateEmbeddedSurface(DocumentEditorViewModel model)
    {
        var surface = new DocumentEditorSurface(model, logging,
        artifacts.RegisterImport, editor => new(editor, authors, logging.CreateLogger<EditorAnnotationGroupsViewModel>()), physicalDisplay,
        nativeSaveAs is null ? null : (editor, selected, ct) => nativeSaveAs(applicationOwner!, editor, selected, ct),
        nativeDownload is null ? null : (editor, selected, ct) => nativeDownload(applicationOwner!, editor, selected, ct),
        nativeEditorMail is null ? null : (editor, selected, ct) => nativeEditorMail(applicationOwner!, editor, selected, ct),
        nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(applicationOwner!, editor, selected, ct),
        nativeSelectionSave is null ? null : (editor, capture, selection, ct) => nativeSelectionSave(applicationOwner!, editor, capture, selection, ct), CreateStampMaintenanceAction(applicationOwner!));
        if (model.ArchiveKey is not null && nativeSave is not null)
            surface.ConfigureNativeSave((editor, ct) => nativeSave(applicationOwner!, editor, ct));
        return surface;
    }

    private async Task<DocumentEditorViewModel> AcquireEmbeddedAsync(DocumentEditingOwnerKey key, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (reviewingShutdown || disposed || LocalWindowCount60 + windows.Count + opening.Count + embedded.Count + panes.Count(pane => pane.OpeningKey is not null) > DocumentEditingOwnerRegistry.MaximumOwners)
            throw new DocumentContentException("Редактор закрывается или достигнут предел открытых изображений.");
        var lease = await Host.AcquireAsync(key, token); DocumentEditorViewModel? model = null; SelectedImageFileObserver? observer = null;
        try
        {
            token.ThrowIfCancellationRequested(); if (reviewingShutdown) throw new OperationCanceledException(token);
            model = new(lease, logging.CreateLogger<DocumentEditorViewModel>()); observer = fileObserver?.Invoke();
            observer?.Select(key.Origin, key.Image); embedded.Add(model, observer); ViewsChanged?.Invoke(this, EventArgs.Empty); return model;
        }
        catch
        {
            if (observer is not null) await observer.DisposeAsync();
            if (model is not null) await model.DisposeAsync(); else await lease.DisposeAsync(); throw;
        }
    }
    /// <summary>Called after actual visual drain; removal is published only after the observer and borrowed model are released.</summary>
    private async Task ReleaseEmbeddedAsync(DocumentEditorViewModel model)
    {
        VerifyDesktop();
        if (embedded.TryGetValue(model, out var observer) && observer is not null) await observer.DisposeAsync();
        await model.DisposeAsync(); embedded.Remove(model); ViewsChanged?.Invoke(this, EventArgs.Empty);
    }
}
