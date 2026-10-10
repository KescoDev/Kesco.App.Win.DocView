using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditingRuntime
{
    private IDocumentStampMaintenanceStore? stampMaintenance;
    private DocumentEditingAccessService? stampMaintenanceAccess;
    private readonly HashSet<DocumentStampMaintenanceWindow> stampMaintenanceWindows = [];
    internal Func<DocumentEditorViewModel, EditorArchiveCopyCapture, EditorCropIntent, CancellationToken, Task>? CreateStampMaintenanceAction(Window owner) =>
        stampMaintenance is null ? null : (editor, expected, crop, token) => OpenStampMaintenanceAsync(owner, editor, expected, crop, token);

    private async Task OpenStampMaintenanceAsync(Window owner, DocumentEditorViewModel editor,
        EditorArchiveCopyCapture expected, EditorCropIntent crop, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (disposed || reviewingShutdown || stampMaintenanceWindows.Count >= 8 || crop.Revision != expected.Revision)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var actor = await authors.ReadCurrentAnnotationAuthorAsync(token);
        if (actor is not { EmployeeId: > 0 }) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        DocumentStampCropCapture? capture = null;
        async Task<bool> FreshOnDesktop(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (disposed || reviewingShutdown || editor.IsClosed || editor.ActivePage?.Id != crop.Page) return false;
            var currentActor = await authors.ReadCurrentAnnotationAuthorAsync(ct);
            if (currentActor?.EmployeeId != actor.EmployeeId || !await artifacts.IsDomainAdministratorAsync(ct)) return false;
            var check = await stampMaintenanceAccess!.ReadAsync(expected.Key.Origin, expected.Key.Image, ct);
            if (check.Availability != DocumentEditingAvailability.Available || check.Access is not { } baseline || baseline.Properties.ActorId != actor.EmployeeId) return false;
            try
            {
                var chosen = new DocumentSaveSelection(editor.State!.Graph.Format, [crop.Page], [], Fragment: crop.SourceBounds);
                var source = editor.CaptureArchiveSelection(baseline, expected, chosen).Source;
                if (capture is null) capture = new(source, crop.Page, crop.SourceBounds);
                else if (!capture.Source.Baseline.Properties.HasSameRevision(source.Baseline.Properties)) return false;
                await Owners.ReadStampCropAsync(capture, false, ct);
                return true;
            }
            catch (DocumentSaveOperationException) { return false; }
        }
        Task<bool> Fresh(CancellationToken ct) => owner.Dispatcher.CheckAccess()
            ? FreshOnDesktop(ct) : owner.Dispatcher.InvokeAsync(() => FreshOnDesktop(ct)).Task.Unwrap();
        if (!await Fresh(token)) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        byte[] bmp = await Owners.ReadStampCropAsync(capture!, true, token);
        try
        {
            var catalog = await stampMaintenance!.ReadCatalogAsync(token);
            if (!await Fresh(token)) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            await using var model = new DocumentStampMaintenanceViewModel(stampMaintenance, actor.EmployeeId, bmp, catalog, Fresh,
                logging.CreateLogger<DocumentStampMaintenanceViewModel>());
            var window = new DocumentStampMaintenanceWindow(model, bmp) { Owner = owner };
            stampMaintenanceWindows.Add(window);
            try { await window.ShowOwnedAsync(token); }
            finally { await window.CloseOwnedAsync(); stampMaintenanceWindows.Remove(window); }
        }
        finally { Array.Clear(bmp); }
    }
    private async Task CloseStampMaintenanceAsync()
    {
        if (applicationOwner is null) return;
        await applicationOwner.Dispatcher.InvokeAsync(async () =>
        {
            foreach (var window in stampMaintenanceWindows.ToArray()) await window.CloseOwnedAsync();
        }).Task.Unwrap();
    }
}
