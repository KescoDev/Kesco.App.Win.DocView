using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Borrows one actual fax read through capture; the outer fax window owns disposal and immutable dispatch identity.</summary>
    internal Task<DocumentSaveResult> SaveFaxAsync(Window owner, int actor, FaxSummary fax, IIncomingFileRead read,
        IFaxWorkspaceStore store, Action<Guid> pinOperation, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (disposed || queueStopped || entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = RunAsync(entryCancellation.Token); entry = pending; return pending;
        async Task<DocumentSaveResult> RunAsync(CancellationToken ct)
        {
            if (await ReadActorAsync(ct) != actor || fax.Saved || !fax.Rights.Read || !fax.Rights.Save)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var current = await store.ReadAsync(actor, fax.Id, ct);
            if (current is null || current.Version != fax.Version || current.FolderId != fax.FolderId || current.Direction != fax.Direction || current.Saved)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var origin = new FaxAcquisitionContext(actor, fax.Id, fax.Direction == FaxDirection.Incoming);
            var capture = await new DocumentFaxSaveCaptureService(new SqlDocumentFaxSaveFactsReader(database),
                logging.CreateLogger<DocumentFaxSaveCaptureService>()).CaptureAsync(origin, actor, new(fax.Id, origin.Incoming), ct);
            var source = await faxSources!.RegisterAsync(capture, read, ct);
            var archives = await repository.DiscoverArchivesAsync(actor, ct);
            if (archives.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            var chooser = new NativeSaveArchiveWindow(archives) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), ct);
            if (chooser.Selected is not { } selected) return Cancelled();
            var typeRows = await ChoicesAsync(LookupKind.DocumentType, ct);
            var personRows = await ChoicesAsync(LookupKind.Person, ct);
            var storageRows = await ChoicesAsync(LookupKind.Storage, ct);
            if (typeRows.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            Guid operation = Guid.NewGuid();
            var defaults = new DocumentSaveDialogServices(types, preferences, templates.Snapshot, similar, MessageRequired: true)
            { AcquiredFaxSource = source, CaptureFaxOperationId = operation };
            DocumentSaveWindow? window = null;
            var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
            // Acquisition namespace authorizes the fax source; saved document reads use the actor's native Work origin.
            var model = new DocumentSaveViewModel(review, saves!, interaction, actor, selected.ArchiveId, new WorkDocumentContext(new(actor, null)),
                DocumentSaveBackend.NativeArchive, new(new(typeRows[0].Id, "", "", null, false, ""), false, false, []),
                defaults, logging.CreateLogger<DocumentSaveViewModel>());
            DocumentSaveRequest? request;
            try
            {
                window = new(model, logging, typeRows, personRows, storageRows, nativeDirectories: true) { Owner = owner };
                await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), ct); request = model.CapturedRequest;
            }
            finally { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
            if (request is null) return Cancelled();
            pinOperation(operation); // Before any awaited admission/dispatch: a lost result must not allocate another save.
            return await new FaxSaveWorkflow(store, saves!).SaveAsync(request, ct);
        }
        static DocumentSaveResult Cancelled() => new(Guid.NewGuid(), DocumentSaveOutcome.NotStarted, DocumentSavePhase.Accepted,
            null, DocumentSaveRequiredSteps.None, DocumentSaveRequiredSteps.None, DocumentSaveIssue.Cancelled, [])
        { Backend = DocumentSaveBackend.NativeArchive };
    }

    /// <summary>Read/reconcile the pinned original operation only, with no source capture, requisites recreation or resubmission.</summary>
    internal Task<DocumentSaveResult> RecoverFaxAsync(int actor, Guid operation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || queueStopped || entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = RunAsync(entryCancellation.Token); entry = pending; return pending;
        async Task<DocumentSaveResult> RunAsync(CancellationToken ct)
        {
            if (await ReadActorAsync(ct) != actor) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            return await saves!.RecoverAsync(operation, ct);
        }
    }
}
