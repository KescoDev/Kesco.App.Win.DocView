using System.Collections.Immutable;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Binds stable native recovery authority before lazy initialization; no simulator or second save owner.</summary>
    internal IAcquisitionSaveConsumer CreateAcquisitionConsumer(Window owner, int actor) => new NativeAcquisitionConsumer(this, owner, actor);

    private sealed class NativeAcquisitionConsumer(NativeDocumentSaveDesktop desktop, Window owner, int actor) : IAcquisitionSaveConsumer
    {
        public string RecoveryAuthority => $"b13:{(int)DocumentSaveBackend.NativeArchive}:{actor}";
        public async ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token) =>
            (await RunAsync(request, sources, false, token)).Receipt;
        public async ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token) =>
            (await ReconcileWithEvidenceAsync(request, token)).Receipt;
        public async ValueTask<DeliveryReconciliation> ReconcileWithEvidenceAsync(AcquisitionRequest request, CancellationToken token) =>
            await RunAsync(request, [], true, token);
        private async Task<DeliveryReconciliation> RunAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources,
            bool recovery, CancellationToken token)
        {
            return await owner.Dispatcher.InvokeAsync(() => desktop.RunAcquisitionAsync(owner, actor, request, sources, recovery, token)).Task.Unwrap();
        }
    }

    private Task<DeliveryReconciliation> RunAcquisitionAsync(Window owner, int actor, AcquisitionRequest request,
        ImmutableArray<IIncomingFileRead> sources, bool recovery, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (disposed || queueStopped || entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = ExecuteAsync(entryCancellation.Token); entry = pending; return pending;
        async Task<DeliveryReconciliation> ExecuteAsync(CancellationToken ct)
        {
            if (actor <= 0 || request.ActorId != actor || await ReadActorAsync(ct) != actor)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var consumer = new SingleFileAcquisitionSaveConsumer(editing.Artifacts, saves!, actor, DocumentSaveBackend.NativeArchive,
                (capture, held, cancellation) => ReviewAcquisitionAsync(owner, capture, held, cancellation));
            return recovery ? await consumer.ReconcileWithEvidenceAsync(request, ct) : new(await consumer.ImportAsync(request, sources, ct));
        }
    }

    private async Task<DocumentSaveRequest?> ReviewAcquisitionAsync(Window owner, AcquisitionRequest capture,
        LocalDocumentSaveSource held, CancellationToken token)
    {
        if (!owner.Dispatcher.CheckAccess())
            return await owner.Dispatcher.InvokeAsync(() => ReviewAcquisitionAsync(owner, capture, held, token)).Task.Unwrap();
        if (capture.Mode != AcquisitionMode.NewDocument)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var archives = await repository.DiscoverArchivesAsync(capture.ActorId, token);
        var chooser = new NativeSaveArchiveWindow(archives) { Owner = owner };
        try { await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), token); }
        finally { await chooser.CloseOwnedAsync(); }
        if (chooser.Selected is not { } selected) return null;
        var typeRows = await ChoicesAsync(LookupKind.DocumentType, token);
        var personRows = await ChoicesAsync(LookupKind.Person, token);
        var storageRows = await ChoicesAsync(LookupKind.Storage, token);
        if (typeRows.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        DocumentSaveWindow? window = null;
        var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
        var services = new DocumentSaveDialogServices(types, preferences, templates.Snapshot, similar)
        {
            CaptureSource = new(capture.IntentId, held, capture.Files.All(file => NativeSourceFormat.FromPath(file.RelativeName) == "TIF")
            ? EditingOutputFormat.Tiff : EditingOutputFormat.Pdf)
        };
        var model = new DocumentSaveViewModel(review, saves!, interaction, capture.ActorId, selected.ArchiveId,
            new WorkDocumentContext(new(capture.ActorId, null)), DocumentSaveBackend.NativeArchive,
            new(new(typeRows[0].Id, "", "", null, false, ""), false, false, []), services, logging.CreateLogger<DocumentSaveViewModel>());
        try
        {
            window = new(model, logging, typeRows, personRows, storageRows, nativeDirectories: true) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            return model.CapturedRequest;
        }
        finally { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
    }
}
