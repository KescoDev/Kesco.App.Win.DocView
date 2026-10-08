using System.Collections.Immutable;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using DocView.Persistence.SqlServer;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Binds stable native recovery authority before lazy initialization; no simulator or second save owner.</summary>
    internal IAcquisitionSaveConsumer CreateAcquisitionConsumer(Window owner, int actor, NativeAcquisitionTarget? target = null) => new NativeAcquisitionConsumer(this, owner, actor, target);

    /// <summary>Window-owned nonce binds a real immutable SQL capture, not a database or editor identity.</summary>
    internal sealed record NativeAcquisitionTarget(AcquisitionTarget Identity, DocumentMergeFacts Facts);

    /// <summary>Captures an unsigned existing document before opening incoming review; never follows later shell selection.</summary>
    internal async Task<NativeAcquisitionTarget> CaptureAcquisitionTargetAsync(DocumentReadContext origin, int documentId, int actor, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        var target = await ReadAcquisitionTargetAsync(origin, documentId, actor, deadline.Token);
        if (target.MainImageId is not { } image || !target.Properties.Signatures.IsEmpty)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return new(new(documentId, image, Guid.NewGuid(), false), target);
    }

    private async Task<DocumentMergeFacts> ReadAcquisitionTargetAsync(DocumentReadContext origin, int documentId, int actor, CancellationToken token)
    {
        if (origin is SimulatorDocumentContext) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var reader = new SqlDocumentPropertyStore(database);
        var before = await reader.ReadAsync(origin, documentId, token);
        var images = await new SqlDocumentContentReader(database, Environment.MachineName).ReadAsync(origin, documentId, token);
        var after = await reader.ReadAsync(origin, documentId, token);
        if (before is null || images is null || after is null || after.ActorId != actor ||
            after.AllowedFields != DocumentPropertyFields.All || !before.HasSameRevision(after))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var facts = new DocumentMergeFacts(origin, after, [.. images.Images], images.MainImageId); facts.Validate(); return facts;
    }

    private sealed class NativeAcquisitionConsumer(NativeDocumentSaveDesktop desktop, Window owner, int actor, NativeAcquisitionTarget? target) : IAcquisitionSaveConsumer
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
            return await owner.Dispatcher.InvokeAsync(() => desktop.RunAcquisitionAsync(owner, actor, request, sources, recovery, target, token)).Task.Unwrap();
        }
    }

    private Task<DeliveryReconciliation> RunAcquisitionAsync(Window owner, int actor, AcquisitionRequest request,
        ImmutableArray<IIncomingFileRead> sources, bool recovery, NativeAcquisitionTarget? target, CancellationToken token)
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
                (capture, held, cancellation) => ReviewAcquisitionAsync(owner, capture, held, target, cancellation));
            return recovery ? await consumer.ReconcileWithEvidenceAsync(request, ct) : new(await consumer.ImportAsync(request, sources, ct));
        }
    }

    private async Task<DocumentSaveRequest?> ReviewAcquisitionAsync(Window owner, AcquisitionRequest capture,
        LocalDocumentSaveSource held, NativeAcquisitionTarget? target, CancellationToken token)
    {
        if (!owner.Dispatcher.CheckAccess())
            return await owner.Dispatcher.InvokeAsync(() => ReviewAcquisitionAsync(owner, capture, held, target, token)).Task.Unwrap();
        if (capture.Mode == AcquisitionMode.AddToCurrent)
        {
            if (target is null || capture.Target != target.Identity || target.Identity.Signed ||
                !target.Facts.HasSameRevision(await ReadAcquisitionTargetAsync(target.Facts.Origin, target.Identity.DocumentId, capture.ActorId, token)))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        }
        else if (capture.Mode != AcquisitionMode.NewDocument || target is not null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var archives = await repository.DiscoverArchivesAsync(capture.ActorId, token);
        var chooser = new NativeSaveArchiveWindow(archives) { Owner = owner };
        try { await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), token); }
        finally { await chooser.CloseOwnedAsync(); }
        if (chooser.Selected is not { } selected) return null;
        var typeRows = await ChoicesAsync(LookupKind.DocumentType, token);
        var personRows = await ChoicesAsync(LookupKind.Person, token);
        var storageRows = await ChoicesAsync(LookupKind.Storage, token);
        if (target is not null)
        {
            var facts = target.Facts; var properties = facts.Properties;
            var input = new DocumentPropertyDraft(properties.Values, !string.IsNullOrEmpty(properties.Values.Name),
                string.IsNullOrEmpty(properties.Values.Number), [.. properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId)]);
            var request = new DocumentSaveRequest(capture.IntentId, capture.ActorId, facts.Origin, properties, held,
                new(DocumentSaveMode.NewImage, selected.ArchiveId, properties.DocumentId, null, null, false, null, input),
                new(capture.Files.All(file => NativeSourceFormat.FromPath(file.RelativeName) == "TIF") ? EditingOutputFormat.Tiff : EditingOutputFormat.Pdf, [], []), [], null, []);
            DocumentRenditionSaveWindow? rendition = null;
            var renditionInteraction = new DocumentSaveInteraction(owner.Dispatcher, () => rendition ?? owner, editing.Artifacts.RegisterImport);
            var renditionModel = new DocumentRenditionSaveViewModel(request, DocumentSaveBackend.NativeArchive, boundary!, saves!, renditionInteraction,
                logging.CreateLogger<DocumentRenditionSaveViewModel>(), captureOnly: true);
            try
            {
                rendition = new(renditionModel, facts, logging, typeRows, personRows, nativeDirectories: true, storages: storageRows) { Owner = owner };
                await OwnedWindowRequest.ObserveAsync(rendition, rendition.ShowAsync(), token);
                if (renditionModel.CapturedRequest is null) return null;
                if (!facts.HasSameRevision(await ReadAcquisitionTargetAsync(facts.Origin, properties.DocumentId, capture.ActorId, token)))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                return renditionModel.CapturedRequest;
            }
            finally { if (rendition is not null) await rendition.CloseOwnedAsync(); else await renditionModel.DisposeAsync(); }
        }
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
