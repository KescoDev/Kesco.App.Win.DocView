using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    // Unknown saves retain their input until the existing save queue and native preparation handoff have drained.
    private readonly List<LocalEditorDocumentSaveImport> retainedLocalSources = [];

    private async Task ReleaseLocalSourceAsync(LocalEditorDocumentSaveImport source)
    {
        await source.DisposeAsync(); retainedLocalSources.Remove(source);
    }

    private async Task ShowLocalEditorAsync(Window owner, DocumentReadContext? origin, DocumentEditorViewModel editor,
        bool selectedOnly, int? existingDocument, CancellationToken token)
    {
        var capture = await editor.CaptureOutputCopyAsync(selectedOnly, token);
        var source = new LocalEditorDocumentSaveImport(editing.Artifacts, capture); retainedLocalSources.Add(source);
        bool handedOff = false;
        try
        {
            await source.InitializeAsync(token);
            int actor = await ReadActorAsync(token);
            using var discovery = CancellationTokenSource.CreateLinkedTokenSource(token);
            discovery.CancelAfter(TimeSpan.FromMinutes(2));
            var archives = await repository.DiscoverArchivesAsync(actor, discovery.Token);
            if (archives.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            var chooser = new NativeSaveArchiveWindow(archives) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), token);
            if (chooser.Selected is not { } archive) return;
            source.RequireCurrent();
            var context = origin ?? new WorkDocumentContext(new WorkFolderKey(actor, null));
            if (context is SimulatorDocumentContext) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            handedOff = true;
            if (existingDocument is { } documentId)
                await ShowRenditionAsync(owner, context, documentId, archive.ArchiveId, token, initial: source);
            else await ShowNewDocumentDialogAsync(owner, actor, archive.ArchiveId, context, token, initial: source);
        }
        finally { if (!handedOff) await ReleaseLocalSourceAsync(source); }
    }

    private async Task<DocumentSavePickedSource?> CorrectPickedSourceAsync(Window owner, DocumentSavePickedSource picked,
        int actor, List<LocalEditorDocumentSaveImport> inputs, CancellationToken token)
    {
        var workspace = new ImageOutputWorkspace(editing.Artifacts, null!, null!, null!, authors, actor,
            Environment.MachineName, logging);
        DocumentSaveSourceReviewWindow? window = null;
        try
        {
            await workspace.AddLocalAsync(picked.Registration.Selection, "Документ", OutputLocalProvenance.FreeFile, token);
            window = new(workspace, editing.Artifacts, logging) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            if (window.Result is not { } result) return null;
            retainedLocalSources.Add(result); inputs.Add(result);
            return new(result.Registration, result.Format);
        }
        finally
        {
            try { if (window is not null) await window.CloseOwnedAsync(); else await workspace.DisposeAsync(); }
            finally
            {
                if (window?.Result is { } untransferred && !inputs.Contains(untransferred))
                {
                    retainedLocalSources.Add(untransferred);
                    await ReleaseLocalSourceAsync(untransferred);
                }
            }
        }
    }
}
