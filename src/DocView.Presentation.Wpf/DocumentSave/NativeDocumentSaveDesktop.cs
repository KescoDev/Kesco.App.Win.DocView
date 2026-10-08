using System.IO;
using System.Windows;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Native desktop composition borrowing the existing editor/artifact owner and original SQL use cases.</summary>
/// <remarks>No simulator boundary is accepted. One awaited entry owns discovery and child windows. Parent closure
/// cancels and joins that entry before disposing the save queue and transferring temporary preparations to verified
/// durable evidence. Unknown outcomes survive restart without replay; native archive data never goes to JSON catalogs.</remarks>
internal sealed partial class NativeDocumentSaveDesktop(SqlDatabaseExecutor database, IEditingAnnotationAuthorReader authors,
    ILookupReader lookups, DocumentEditingRuntime editing, ILoggerFactory logging,
    Func<int, IDocumentSavePostSaveActions> actions) : IAsyncDisposable
{
    private readonly INativeDocumentSaveRepository repository = new SqlNativeDocumentSaveRepository(database, database, database, Environment.MachineName);
    private readonly DocumentSaveTemplateSession templates = new();
    private readonly DocumentSavePreferencesService preferences = new(new SqlDocumentSavePreferencesStore(database), logging.CreateLogger<DocumentSavePreferencesService>());
    private readonly DocumentCreationReviewService review = new(new SqlDocumentCreationFactsReader(database), logging.CreateLogger<DocumentCreationReviewService>());
    private readonly DocumentCreationTypeService types = new(new SqlDocumentCreationTypeReader(database), logging.CreateLogger<DocumentCreationTypeService>());
    private readonly DocumentCreationSimilarService similar = new(new SqlDocumentCreationSimilarReader(database), logging.CreateLogger<DocumentCreationSimilarService>());
    private DocumentSaveCoordinator? saves;
    private NativeDocumentSaveBoundary? boundary;
    private DocumentSavePreparation? preparation;
    private ProcessDocumentSaveJournal? journal;
    private ProcessDocumentSaveArtifactStore? durable;
    private NativeFaxSourceRegistry? faxSources;
    private int actorId;
    private CancellationTokenSource? entryCancellation;
    private Task? entry;
    private bool queueStopped, disposed;

    /// <summary>Captures the actual current origin; missing origin uses the authenticated actor's own Work root.</summary>
    internal Task ShowNewAsync(Window owner, DocumentReadContext? origin, CancellationToken token, int? existingDocument = null,
        DocumentEditorViewModel? editor = null, bool selectedOnly = false)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (disposed || queueStopped) throw new ObjectDisposedException(nameof(NativeDocumentSaveDesktop));
        if (entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        entry = ShowOwnedAsync(owner, origin, entryCancellation.Token, existingDocument, editor, selectedOnly);
        return entry;
    }

    private async Task ShowOwnedAsync(Window owner, DocumentReadContext? origin, CancellationToken token, int? existingDocument,
        DocumentEditorViewModel? editor, bool selectedOnly)
    {
        int currentActor = await ReadActorAsync(token);
        EditorArchiveSaveIntent? editingSource = null;
        if (editor is not null)
        {
            if (existingDocument is not null || editor.ArchiveKey is not { } key)
                throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            var access = new DocumentEditingAccessService(new(new SqlDocumentPropertyStore(database), logging.CreateLogger<DocumentPropertyService>()),
                new SqlDocumentContentReader(database, Environment.MachineName), logging.CreateLogger<DocumentEditingAccessService>());
            var current = await access.ReadAsync(key.Origin, key.Image, token);
            if (current.Access is not { } baseline || current.Availability != DocumentEditingAvailability.Available)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            editingSource = editor.CaptureArchiveSave(baseline, selectedOnly);
            origin = baseline.Origin;
        }
        IReadOnlyList<NativeDocumentSaveArchive> archives;
        using (var discovery = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            discovery.CancelAfter(TimeSpan.FromMinutes(2));
            archives = await repository.DiscoverArchivesAsync(currentActor, discovery.Token);
        }
        if (archives.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var chooser = new NativeSaveArchiveWindow(archives) { Owner = owner };
        await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), token);
        if (chooser.Selected is not { } selected) return;
        var typeRows = await ChoicesAsync(LookupKind.DocumentType, token);
        var personRows = await ChoicesAsync(LookupKind.Person, token);
        var storageRows = await ChoicesAsync(LookupKind.Storage, token);
        if (typeRows.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var context = origin ?? new WorkDocumentContext(new WorkFolderKey(currentActor, null));
        if (context is SimulatorDocumentContext) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (existingDocument is { } documentId)
        {
            await ShowRenditionAsync(owner, context, documentId, selected.ArchiveId, typeRows, personRows, storageRows, token); return;
        }
        DocumentSaveWindow? window = null;
        var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
        var input = new DocumentPropertyDraft(new(typeRows[0].Id, "", "", null, false, ""), false, false, []);
        var defaults = new DocumentSaveDialogServices(types, preferences, templates.Snapshot, similar);
        var model = new DocumentSaveViewModel(review, saves!, interaction, currentActor, selected.ArchiveId, context,
            DocumentSaveBackend.NativeArchive, input, defaults, logging.CreateLogger<DocumentSaveViewModel>(), editingSource);
        try
        {
            window = new(model, logging, typeRows, personRows, storageRows, nativeDirectories: true) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
        }
        finally
        {
            if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync();
        }
    }

    /// <summary>Bounded directory composition refuses overflow explicitly rather than silently dropping native choices.</summary>
    private async Task<IReadOnlyList<LookupEntry>> ChoicesAsync(LookupKind kind, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        var rows = new List<LookupEntry>();
        while (true)
        {
            var page = await lookups.ReadLookupAsync(kind, "", new(rows.Count, 200), deadline.Token);
            if (page.Items.Count > 200 || rows.Count + page.Items.Count > 1024)
                throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            rows.AddRange(page.Items);
            if (!page.HasMore) return rows.AsReadOnly();
            if (page.Items.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        }
    }

    private void EnsureRuntime(int currentActor)
    {
        if (saves is not null) return;
        actorId = currentActor;
        string worker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        journal = new(worker, logging.CreateLogger<ProcessDocumentSaveJournal>());
        durable = new(editing.Artifacts, worker, logging.CreateLogger<ProcessDocumentSaveArtifactStore>());
        var staging = new NativeDocumentSaveStaging(repository, durable, journal, worker, currentActor, logging.CreateLogger<NativeDocumentSaveStaging>());
        boundary = new NativeDocumentSaveBoundary(repository, staging, currentActor);
        faxSources = new(editing.Artifacts, new SqlDocumentFaxSaveFactsReader(database), currentActor, logging.CreateLogger<NativeFaxSourceRegistry>());
        preparation = new(editing.Artifacts, editing.Artifacts, logging.CreateLogger<DocumentSavePreparation>(), editing.Owners, faxSources: faxSources);
        var finalization = new DocumentSaveFinalization(new SqlDocumentSaveFinalizationStore(database, database), logging.CreateLogger<DocumentSaveFinalization>());
        var followups = new DocumentSaveFollowUps(templates, preferences, actions(currentActor), logging.CreateLogger<DocumentSaveFollowUps>());
        saves = new(boundary, preparation, staging, journal, boundary, finalization, followups, logging.CreateLogger<DocumentSaveCoordinator>());
    }

    /// <summary>Captures an existing native target and imports a distinct new image; replacement remains a separate capability.</summary>
    private async Task ShowRenditionAsync(Window owner, DocumentReadContext context, int documentId, int archiveId,
        IReadOnlyList<LookupEntry> typeRows, IReadOnlyList<LookupEntry> personRows, IReadOnlyList<LookupEntry> storageRows, CancellationToken token)
    {
        var propertyReader = new SqlDocumentPropertyStore(database);
        var contentReader = new SqlDocumentContentReader(database, Environment.MachineName);
        DocumentMergeFacts target;
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            deadline.CancelAfter(TimeSpan.FromMinutes(1));
            var before = await propertyReader.ReadAsync(context, documentId, deadline.Token);
            var content = await contentReader.ReadAsync(context, documentId, deadline.Token);
            var after = await propertyReader.ReadAsync(context, documentId, deadline.Token);
            if (before is null || after is null || content is null || before.ActorId != actorId || before.AllowedFields != DocumentPropertyFields.All || !before.HasSameRevision(after))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            target = new(context, after, [.. content.Images], content.MainImageId); target.Validate();
        }
        var picker = new DocumentSaveInteraction(owner.Dispatcher, () => owner, editing.Artifacts.RegisterImport);
        var picked = await picker.PickSourceAsync(token); if (picked is null) return;
        DocumentRenditionSaveWindow? window = null;
        DocumentRenditionSaveViewModel? model = null;
        try
        {
            var properties = target.Properties;
            var input = new DocumentPropertyDraft(properties.Values, !string.IsNullOrEmpty(properties.Values.Name),
                string.IsNullOrEmpty(properties.Values.Number), [.. properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId)]);
            var request = new DocumentSaveRequest(Guid.NewGuid(), actorId, context, properties, new LocalDocumentSaveSource(picked.Registration.Selection),
                new(DocumentSaveMode.NewImage, archiveId, documentId, null, null, target.MainImageId is null, null, input),
                new(picked.SuggestedFormat, [], []), [], null, []);
            var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
            model = new(request, DocumentSaveBackend.NativeArchive, boundary!, saves!, interaction,
                logging.CreateLogger<DocumentRenditionSaveViewModel>(), picked.Registration);
            window = new(model, target, logging, typeRows, personRows, nativeDirectories: true, storages: storageRows) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
        }
        finally
        {
            if (window is not null) await window.CloseOwnedAsync(); else if (model is not null) await model.DisposeAsync(); else picked.Registration.Dispose();
        }
    }

    /// <summary>Cancels and observes the actual entry/owned windows; cancellation itself does not revoke committed effects.</summary>
    internal async Task CloseWindowsAsync()
    {
        if (entryCancellation is not null) await entryCancellation.CancelAsync();
        if (entry is not { } pending) return;
        try { await pending; }
        catch (OperationCanceledException) when (entryCancellation?.IsCancellationRequested == true) { }
        catch (Exception error)
        {
            // Entry errors are already presented by its root action; teardown failures must still retain the parent.
            if (error is not (DocumentSaveOperationException or DatabaseFailureException or DatabaseArchiveDiscoveryCapacityException)) throw;
        }
    }

    /// <summary>Called before the borrowed editor/artifact provider stops; failure preserves durable recovery evidence.</summary>
    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        await CloseWindowsAsync();
        if (saves is not null && !queueStopped) { await saves.DisposeAsync(); queueStopped = true; }
        await ReleaseUdcAsync();
        if (preparation is not null) await preparation.TransferNativeForShutdownAsync(journal!, durable!, CancellationToken.None);
        if (faxSources is not null) await faxSources.DisposeAsync();
        entryCancellation?.Dispose(); disposed = true;
    }
}
