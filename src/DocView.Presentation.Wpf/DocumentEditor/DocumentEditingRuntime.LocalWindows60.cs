using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditingRuntime
{
    private readonly Dictionary<string, DocumentEditorWindow> localWindows60 = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task> localOpening60 = new(StringComparer.OrdinalIgnoreCase);
    private int LocalWindowCount60 => localWindows60.Count + localOpening60.Count;
    internal bool HasLocalWindow60(string path) => localWindows60.ContainsKey(path) || localOpening60.ContainsKey(path);

    internal async Task OpenLocalWindow60Async(string path, Window owner, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (reviewingShutdown || disposed) throw new InvalidOperationException("Editor runtime is closing.");
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Expected absolute file path.", nameof(path));
        path = Path.GetFullPath(path);
        if (localWindows60.TryGetValue(path, out var displayed)) { Activate(displayed); return; }
        if (localOpening60.TryGetValue(path, out var pending)) { await pending.WaitAsync(token); return; }
        if (LocalWindowCount60 + windows.Count + opening.Count + embedded.Count + panes.Count(pane => pane.OpeningKey is not null) >= DocumentEditingOwnerRegistry.MaximumOwners)
            throw new DocumentContentException("Достигнут предел открытых редакторов.");
        var operation = OpenLocalWindowCore60Async(path, owner, token); localOpening60.Add(path, operation);
        try { await operation; }
        finally { localOpening60.Remove(path); }
    }

    private async Task OpenLocalWindowCore60Async(string path, Window owner, CancellationToken token)
    {
        var model = await OpenLocalFileAsync(path, owner, token);
        DocumentEditorWindow? window = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (reviewingShutdown || disposed) throw new OperationCanceledException(token);
            window = CreateOwnedEditorWindow60(model, null);
            window.Title = Path.GetFileName(path);
            localWindows60.Add(path, window);
            window.Closed += (_, _) => localWindows60.Remove(path);
            window.Show();
        }
        catch
        {
            localWindows60.Remove(path);
            if (window is not null) await window.AbortOpeningAsync(); else await model.DisposeAsync();
            throw;
        }
    }

    private DocumentEditorWindow CreateOwnedEditorWindow60(DocumentEditorViewModel model, SelectedImageFileObserver? observer)
    {
        DocumentEditorWindow? window = null;
        window = new DocumentEditorWindow(model, logging, observer, artifacts.RegisterImport,
            editor => new EditorAnnotationGroupsViewModel(editor, authors, logging.CreateLogger<EditorAnnotationGroupsViewModel>()), physicalDisplay,
            nativeSaveAs is null ? null : (editor, selected, ct) => nativeSaveAs(window ?? applicationOwner!, editor, selected, ct),
            nativeDownload is null ? null : (editor, selected, ct) => nativeDownload(window ?? applicationOwner!, editor, selected, ct),
            nativeEditorMail is null ? null : (editor, selected, ct) => nativeEditorMail(window ?? applicationOwner!, editor, selected, ct),
            nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(window ?? applicationOwner!, editor, selected, ct),
            nativeSelectionSave is null ? null : (editor, capture, selection, ct) => nativeSelectionSave(window ?? applicationOwner!, editor, capture, selection, ct),
            stampMaintenance is null ? null : (editor, capture, crop, ct) => OpenStampMaintenanceAsync(window ?? applicationOwner!, editor, capture, crop, ct))
        { Owner = applicationOwner };
        if (model.ArchiveKey is not null && nativeSave is not null)
            window.ConfigureNativeSave((editor, ct) => nativeSave(window, editor, ct));
        return window;
    }
}
