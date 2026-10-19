using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Встроенная основная панель с теми же владельцем, наблюдателями источника и проверкой закрытия, что окна редактора.</summary>
internal sealed partial class DocumentEditingRuntime
{
    private readonly List<DocumentEditorPaneViewModel> panes = [];
    private readonly Dictionary<DocumentEditorViewModel, SelectedImageFileObserver?> embedded = [];

    /// <summary>Создаёт отложенную переносимую панель основной поверхности; поверхность владеет завершением представления и последующим освобождением панели.</summary>
    internal DocumentEditorPaneViewModel CreatePane(PreviewViewModel preview, Func<DocumentEditorViewModel, Task> drainVisual)
    {
        var pane = new DocumentEditorPaneViewModel(preview, AcquireEmbeddedAsync, drainVisual, ReleaseEmbeddedAsync,
            logging.CreateLogger<DocumentEditorPaneViewModel>());
        pane.PropertyChanged += PaneChanged; panes.Add(pane); preview.ConfigureTransitionGuard(pane); return pane;
    }
    private void PaneChanged(object? sender, PropertyChangedEventArgs args) => ViewsChanged?.Invoke(this, EventArgs.Empty);
    /// <summary>Использует обычную зафиксированную команду входа с конечной отменой для основной встроенной панели.</summary>
    internal DocumentEditorEntryViewModel CreatePaneEntry(PreviewViewModel preview, DocumentEditorPaneViewModel pane) =>
        new(preview, pane.OpenAsync, logging.CreateLogger<DocumentEditorEntryViewModel>(), pane);

    /// <summary>Создаёт только представление уже полученной общей модели; срок жизни потребителя принадлежит поверхности содержимого.</summary>
    internal DocumentEditorSurface CreateEmbeddedSurface(DocumentEditorViewModel model) => new(model, logging,
        artifacts.RegisterImport, editor => new(editor, authors, logging.CreateLogger<EditorAnnotationGroupsViewModel>()), physicalDisplay,
        nativeSaveAs is null ? null : (editor, selected, ct) => nativeSaveAs(applicationOwner!, editor, selected, ct),
        nativeDownload is null ? null : (editor, selected, ct) => nativeDownload(applicationOwner!, editor, selected, ct),
        nativeEditorMail is null ? null : (editor, selected, ct) => nativeEditorMail(applicationOwner!, editor, selected, ct),
        nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(applicationOwner!, editor, selected, ct),
        nativeSelectionSave is null ? null : (editor, capture, selection, ct) => nativeSelectionSave(applicationOwner!, editor, capture, selection, ct), CreateStampMaintenanceAction(applicationOwner!));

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
    /// <summary>Вызывается после фактического завершения представления; удаление сообщается только после освобождения наблюдателя и заимствованной модели.</summary>
    private async Task ReleaseEmbeddedAsync(DocumentEditorViewModel model)
    {
        VerifyDesktop();
        if (embedded.TryGetValue(model, out var observer) && observer is not null) await observer.DisposeAsync();
        await model.DisposeAsync(); embedded.Remove(model); ViewsChanged?.Invoke(this, EventArgs.Empty);
    }
}
