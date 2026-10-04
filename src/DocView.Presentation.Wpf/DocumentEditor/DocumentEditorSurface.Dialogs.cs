using System.Windows;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Owned modeless style/output requests; the main surface supplies finite, observed local commands.</summary>
internal sealed partial class DocumentEditorSurface
{
    private async Task GroupsAsync(CancellationToken token)
    {
        if (createGroups is null) return;
        await using var model = createGroups(editor); var window = new EditorAnnotationGroupsWindow(model);
        await ShowChildAsync(window, window.PickAsync, token);
        if (window.Result is { } result && !editor.TryApplyAnnotationView(result)) error = "Страница изменилась. Откройте диалог отображения заново.";
    }
    private async Task ImportAsync(CancellationToken token)
    {
        if (registerImport is null || Window.GetWindow(this) is not { } owner) return;
        var before = editor.ActivePage is { IsIncluded: true } active ? active.Id : (Guid?)null;
        var path = CancellableEditorFilePicker.Select(owner, token);
        if (path is null) return;
        token.ThrowIfCancellationRequested();
        using var selection = registerImport(path);
        await editor.ImportCommand.ExecuteAsync(new EditorImportIntent(selection.Selection, [], before));
    }
    private async Task ApplyAsync(bool all, CancellationToken token)
    {
        if (editor.ActivePage is not { } page || editor.State is not { } state) return;
        var capture = editor.CaptureOutputOptions(new(page.Color, page.AnnotationOutput, page.StampOutput, state.Graph.Format), all);
        using var model = new EditorOutputOptionsDialogViewModel(editor, capture);
        var window = new EditorOutputOptionsWindow(model);
        await ShowChildAsync(window, window.PickAsync, token);
        if (window.Result is { } intent) await editor.ApplyOutputOptionsCommand.ExecuteAsync(intent);
    }
    private async Task EditAnnotationAsync(CancellationToken token)
    {
        using var model = EditorAnnotationDialogViewModel.EditSelected(editor);
        var window = new EditorAnnotationWindow(model);
        await ShowChildAsync(window, window.PickAsync, token);
        if (window.Result is { } intent) await editor.EditAnnotationCommand.ExecuteAsync(intent);
    }
    private async void SelectionCompleted(object? sender, EventArgs args)
    {
        if (closing || creationKind is not { } kind || page.Selection.SourceSelection is not { } bounds) return;
        // One local command owns both the displayed child and the subsequent immutable intent dispatch.
        creationKind = null; page.FragmentMode = false;
        var command = createAnnotationRequest ??= Local(async token =>
        {
            using var model = EditorAnnotationDialogViewModel.Create(editor, pendingKind, pendingBounds);
            var window = new EditorAnnotationWindow(model);
            await ShowChildAsync(window, window.PickAsync, token);
            if (window.Result is { } intent) await editor.AddAnnotationCommand.ExecuteAsync(intent);
        }, () => editor.CanEdit && editor.ActiveAnnotations is not null);
        if (command.IsRunning) return;
        pendingKind = kind; pendingBounds = bounds;
        await command.ExecuteAsync();
    }
    private AsyncUiCommand? createAnnotationRequest;
    private EditingAnnotationKind pendingKind;
    private EditingRectangle pendingBounds;
    private async Task ShowChildAsync(Window window, Func<Task> show, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); window.Owner = Window.GetWindow(this); children.Add(window);
        try { await OwnedWindowRequest.ObserveAsync(window, show(), token); }
        finally { children.Remove(window); if (window.IsVisible) window.Close(); }
    }
}
