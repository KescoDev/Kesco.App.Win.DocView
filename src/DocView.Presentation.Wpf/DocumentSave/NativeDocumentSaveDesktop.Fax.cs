using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Заимствует фактическое чтение факса на время фиксации; внешнее окно факса владеет освобождением и неизменной идентичностью отправки.</summary>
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
            Guid operation = Guid.NewGuid();
            var defaults = new DocumentSaveDialogServices(types, preferences, templates.Snapshot, similar, MessageRequired: true)
            { AcquiredFaxSource = source, CaptureFaxOperationId = operation };
            DocumentSaveWindow? window = null;
            var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
            // Пространство имён получения документов разрешает источник факса; сохранённые документы читаются с исходным происхождением Work действующего лица.
            var model = new DocumentSaveViewModel(review, saves!, interaction, actor, selected.ArchiveId, new WorkDocumentContext(new(actor, null)),
                DocumentSaveBackend.NativeArchive, new(new(0, "", "", null, false, ""), false, false, []),
                defaults, logging.CreateLogger<DocumentSaveViewModel>());
            DocumentSaveRequest? request;
            try
            {
                window = new(model, logging, [], [], [], nativeDirectories: true, directories: directories) { Owner = owner };
                await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), ct); request = model.CapturedRequest;
            }
            finally { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
            if (request is null) return Cancelled();
            pinOperation(operation); // До любого ожидаемого допуска или отправки: потерянный результат не должен выделять новое сохранение.
            return await new FaxSaveWorkflow(store, saves!).SaveAsync(request, ct);
        }
        static DocumentSaveResult Cancelled() => new(Guid.NewGuid(), DocumentSaveOutcome.NotStarted, DocumentSavePhase.Accepted,
            null, DocumentSaveRequiredSteps.None, DocumentSaveRequiredSteps.None, DocumentSaveIssue.Cancelled, [])
        { Backend = DocumentSaveBackend.NativeArchive };
    }

    /// <summary>Читает и сверяет только закреплённую исходную операцию без фиксации источника, воссоздания реквизитов и повторной отправки.</summary>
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
