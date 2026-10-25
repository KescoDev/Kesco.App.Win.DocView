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
    CatalogBrowser catalog, DocumentEditingRuntime editing, ILoggerFactory logging,
    Func<int, IDocumentSavePostSaveActions> actions, NativeCopyCaptureProviders? copyProviders = null, IManagementDiagnostics? management = null,
    IDocumentSaveContentObserver? contentObserver = null) : IAsyncDisposable
{
    internal NativeDocumentSaveDesktop(SqlDatabaseExecutor database, IEditingAnnotationAuthorReader authors,
        CatalogBrowser catalog, DocumentEditingRuntime editing, ILoggerFactory logging,
        Func<int, IDocumentSavePostSaveActions> actions, NativeCopyCaptureProviders? copyProviders, IManagementDiagnostics? management)
        : this(database, authors, catalog, editing, logging, actions, copyProviders, management, null) { }
    // Retain the exact pre-diagnostics constructor for existing reflection-based
    // controlled ports; normal production composition supplies the borrowed observer.
    internal NativeDocumentSaveDesktop(SqlDatabaseExecutor database, IEditingAnnotationAuthorReader authors,
        CatalogBrowser catalog, DocumentEditingRuntime editing, ILoggerFactory logging,
        Func<int, IDocumentSavePostSaveActions> actions, NativeCopyCaptureProviders? copyProviders)
        : this(database, authors, catalog, editing, logging, actions, copyProviders, null) { }

    private readonly INativeDocumentSaveRepository repository = new SqlNativeDocumentSaveRepository(database, database, database, Environment.MachineName);
    private readonly DocumentSaveTemplateSession templates = new();
    private readonly PagedSaveDirectoryViewModel directories = new(catalog);
    private readonly DocumentSavePreferencesService preferences = new(new SqlDocumentSavePreferencesStore(database), logging.CreateLogger<DocumentSavePreferencesService>());
    private readonly DocumentCreationReviewService review = new(new SqlDocumentCreationFactsReader(database), logging.CreateLogger<DocumentCreationReviewService>());
    private readonly DocumentCreationTypeService types = new(new SqlDocumentCreationTypeReader(database), logging.CreateLogger<DocumentCreationTypeService>());
    private readonly DocumentCreationSimilarService similar = new(new SqlDocumentCreationSimilarReader(database), logging.CreateLogger<DocumentCreationSimilarService>());
    private DocumentSaveCoordinator? saves;
    private NativeDocumentSaveBoundary? boundary;
    private DocumentSavePreparation? preparation;
    private ProcessDocumentSaveJournal? journal;
    private ProcessDocumentSaveArtifactStore? durable;
    private DocumentSaveRemainders? remainders;
    private NativeFaxSourceRegistry? faxSources;
    private DocumentImageDeletionService? imageDeletion;
    private NativeImageDeletionBoundary? nativeImageDeletion;
    private NativeArchiveMutationBoundary? archiveMutations;
    private readonly HashSet<DocumentImageDeletionWindow> deletionWindows = [];
    private readonly HashSet<DocumentArchiveReviewWindow> mutationWindows = [];
    private int actorId;
    private CancellationTokenSource? entryCancellation;
    private Task? entry;
    private bool queueStopped, disposed;

    /// <summary>Captures the current origin and exact editor revision/selection before any authority read.</summary>
    /// <remarks>Missing origin uses the authenticated actor's own Work root. The existing immutable
    /// editor metadata capture grants no authority; fresh access and sole-consumer preparation still apply.</remarks>
    internal Task ShowNewAsync(Window owner, DocumentReadContext? origin, CancellationToken token, int? existingDocument = null,
        DocumentEditorViewModel? editor = null, bool selectedOnly = false)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (disposed || queueStopped) throw new ObjectDisposedException(nameof(NativeDocumentSaveDesktop));
        if (entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        var source = editor?.ArchiveKey is not null ? editor.CaptureArchiveCopy(selectedOnly) : null;
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        entry = editor is { ArchiveKey: null }
            ? ShowLocalEditorAsync(owner, origin, editor, selectedOnly, existingDocument, entryCancellation.Token)
            : ShowOwnedAsync(owner, origin, entryCancellation.Token, existingDocument, editor, false, source);
        return entry;
    }

    /// <summary>Copies the captured finished editor graph into a distinct rendition of the captured target.</summary>
    /// <remarks>Never calls archive replication, updates the source image or checkpoints/discards its draft.</remarks>
    internal Task ShowCopyAsync(Window owner, DocumentReadContext targetOrigin, int targetDocumentId,
        DocumentEditorViewModel editor, CancellationToken token, bool selectedOnly = false)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested(); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetDocumentId);
        ObjectDisposedException.ThrowIf(disposed || queueStopped, this);
        if (entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        var source = editor.CaptureArchiveCopy(selectedOnly);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        entry = ShowOwnedAsync(owner, targetOrigin, entryCancellation.Token, targetDocumentId, editor, true, source); return entry;
    }

    /// <summary>Native fragment entry bound to metadata captured before authority awaits.</summary>
    /// <remarks>SavePart retains its companion independently in the existing private journal; retention
    /// grants no source replacement authority. Fresh access and exact captured graph still gate encoding.</remarks>
    internal Task ShowSelectionAsync(Window owner, DocumentEditorViewModel editor, EditorArchiveCopyCapture expected,
        DocumentSaveSelection chosen, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(chosen);
        ObjectDisposedException.ThrowIf(disposed || queueStopped, this);
        if (entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        entry = ShowOwnedAsync(owner, expected.Key.Origin, entryCancellation.Token, null, editor, false, expected, chosen);
        return entry;
    }

    private async Task ShowOwnedAsync(Window owner, DocumentReadContext? origin, CancellationToken token, int? existingDocument,
        DocumentEditorViewModel? editor, bool copy, EditorArchiveCopyCapture? editorSource = null, DocumentSaveSelection? chosen = null)
    {
        if (editor is not null && editorSource is null || copy && editorSource is null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var captureProviders = copy || editor is not null && copyProviders?.IncludeNewSave == true ? copyProviders : null;
        int currentActor = captureProviders is not null ? await captureProviders.ReadActor(token) : await ReadActorAsync(token);
        EditorArchiveSaveIntent? editingSource = null;
        if (editor is not null)
        {
            if (existingDocument is not null && !copy || editorSource?.Key is not { } key)
                throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            var access = captureProviders is not null ? captureProviders.Access : new DocumentEditingAccessService(new(new SqlDocumentPropertyStore(database), logging.CreateLogger<DocumentPropertyService>()),
                new SqlDocumentContentReader(database, Environment.MachineName), logging.CreateLogger<DocumentEditingAccessService>());
            var current = await access.ReadAsync(key.Origin, key.Image, token);
            token.ThrowIfCancellationRequested();
            if (current.Access is not { } baseline || current.Availability != DocumentEditingAvailability.Available)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            editingSource = chosen is null ? editor.CaptureArchiveSave(baseline, editorSource!) :
                editor.CaptureArchiveSelection(baseline, editorSource!, chosen);
            if (copy) editingSource = editingSource with { Selection = editingSource.Selection with { RetainPageRemainder = false } };
            else origin = baseline.Origin;
        }
        if (captureProviders is not null)
        {
            await captureProviders.Continue(editingSource!, token); return;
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
        var context = origin ?? new WorkDocumentContext(new WorkFolderKey(currentActor, null));
        if (context is SimulatorDocumentContext) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (existingDocument is { } documentId)
        {
            await ShowRenditionAsync(owner, context, documentId, selected.ArchiveId, token, editingSource); return;
        }
        await ShowNewDocumentDialogAsync(owner, currentActor, selected.ArchiveId, context, token, editingSource, chosen);
    }

    private async Task ShowNewDocumentDialogAsync(Window owner, int currentActor, int archiveId, DocumentReadContext context,
        CancellationToken token, EditorArchiveSaveIntent? editingSource = null, DocumentSaveSelection? chosen = null,
        LocalEditorDocumentSaveImport? initial = null)
    {
        var inputs = new List<LocalEditorDocumentSaveImport>();
        if (initial is not null) inputs.Add(initial);
        DocumentSaveWindow? window = null;
        var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport,
            (source, ct) => CorrectPickedSourceAsync(window ?? owner, source, currentActor, inputs, ct));
        var input = new DocumentPropertyDraft(new(0, "", "", null, false, ""), false, false, []);
        var defaults = new DocumentSaveDialogServices(types, preferences, templates.Snapshot, similar)
        {
            InitialSource = initial is null ? null : new(initial.Registration, initial.Format),
            IsInitialSourceCurrent = initial is null ? null : () => initial.IsCurrent
        };
        var model = new DocumentSaveViewModel(review, saves!, interaction, currentActor, archiveId, context,
            DocumentSaveBackend.NativeArchive, input, defaults, logging.CreateLogger<DocumentSaveViewModel>(), editingSource);
        try
        {
            window = new(model, logging, [], [], [], nativeDirectories: true, directories: directories) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            if (chosen?.RetainPageRemainder == true && model.Result is { } result &&
                (result.IsComplete || result.Phase == DocumentSavePhase.Aborted) &&
                remainders!.PendingOperationIds.Contains(result.OperationId))
                await ShowRemainderAsync(owner, result.OperationId, token,
                    result.Phase == DocumentSavePhase.Aborted ? result : null);
        }
        finally
        {
            if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync();
            if (model.Result is null || model.Result.Phase is DocumentSavePhase.Completed or DocumentSavePhase.Aborted)
                foreach (var held in inputs) await ReleaseLocalSourceAsync(held);
        }
    }

    private void EnsureRuntime(int currentActor)
    {
        if (saves is not null) return;
        actorId = currentActor;
        string worker = Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        journal = new(worker, logging.CreateLogger<ProcessDocumentSaveJournal>());
        nativeImageDeletion = new(new SqlNativeImageDeletionRepository(database, database, Environment.MachineName),
            journal, currentActor, logging.CreateLogger<NativeImageDeletionBoundary>());
        imageDeletion = new(nativeImageDeletion, logging.CreateLogger<DocumentImageDeletionService>(), editing.Owners);
        archiveMutations = new(new SqlNativeArchiveMutationRepository(database, database, Environment.MachineName), journal,
            currentActor, logging.CreateLogger<NativeArchiveMutationBoundary>(), editing.Owners);
        durable = new(editing.Artifacts, worker, logging.CreateLogger<ProcessDocumentSaveArtifactStore>());
        remainders = new(journal, logging.CreateLogger<DocumentSaveRemainders>(), editing.Artifacts, editing.Artifacts,
            new NativeDocumentSaveRemainderPersistence(journal, durable, currentActor));
        var staging = new NativeDocumentSaveStaging(repository, durable, journal, worker, currentActor, logging.CreateLogger<NativeDocumentSaveStaging>());
        boundary = new NativeDocumentSaveBoundary(repository, staging, currentActor);
        faxSources = new(editing.Artifacts, new SqlDocumentFaxSaveFactsReader(database), currentActor, logging.CreateLogger<NativeFaxSourceRegistry>());
        preparation = new(editing.Artifacts, editing.Artifacts, logging.CreateLogger<DocumentSavePreparation>(), editing.Owners,
            remainders: remainders, faxSources: faxSources);
        var originalFinalization = new DocumentSaveFinalization(new SqlDocumentSaveFinalizationStore(database, database), logging.CreateLogger<DocumentSaveFinalization>());
        var finalization = new NativeDocumentSaveCompletion(originalFinalization, journal, boundary, new ProtectedNativeCompletionCapture(),
            new DocumentPropertyService(new SqlDocumentPropertyStore(database), logging.CreateLogger<DocumentPropertyService>()), review,
            logging.CreateLogger<NativeDocumentSaveCompletion>());
        var followups = new DocumentSaveFollowUps(templates, preferences, actions(currentActor), logging.CreateLogger<DocumentSaveFollowUps>());
        saves = new(boundary, preparation, staging, journal, boundary, finalization, followups, logging.CreateLogger<DocumentSaveCoordinator>(),
            management: management, contentObserver: contentObserver, editorCompletion: editing.Owners.CreateSaveCompletion(journal, boundary.ProbeAsync));
    }

    /// <summary>Captures an existing native target and imports a distinct new image; replacement remains a separate capability.</summary>
    private async Task ShowRenditionAsync(Window owner, DocumentReadContext context, int documentId, int archiveId,
        CancellationToken token, EditorArchiveSaveIntent? copy = null, LocalEditorDocumentSaveImport? initial = null)
    {
        var inputs = initial is null ? new List<LocalEditorDocumentSaveImport>() : [initial];
        DocumentSavePickedSource? picked = null;
        DocumentRenditionSaveWindow? window = null;
        DocumentRenditionSaveViewModel? model = null;
        try
        {
            if (copy is not null && initial is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            initial?.RequireCurrent();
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
            var picker = new DocumentSaveInteraction(owner.Dispatcher, () => owner, editing.Artifacts.RegisterImport,
                (source, ct) => CorrectPickedSourceAsync(owner, source, actorId, inputs, ct));
            picked = initial is not null ? new(initial.Registration, initial.Format) : copy is null ? await picker.PickSourceAsync(token) : null;
            if (copy is null && picked is null) return;
            initial?.RequireCurrent();
            var properties = target.Properties;
            var input = new DocumentPropertyDraft(properties.Values, !string.IsNullOrEmpty(properties.Values.Name),
                string.IsNullOrEmpty(properties.Values.Number), [.. properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId)]);
            var source = copy is null ? (DocumentSaveSource)new LocalDocumentSaveSource(picked!.Registration.Selection) : copy.Source;
            var selection = copy?.Selection ?? new(picked!.SuggestedFormat, [], []);
            var request = new DocumentSaveRequest(Guid.NewGuid(), actorId, context, properties, source,
                new(copy is null ? DocumentSaveMode.NewImage : DocumentSaveMode.CopyImage, archiveId, documentId, null, null, target.MainImageId is null, null, input),
                selection, [], null, []);
            var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
            model = new(request, DocumentSaveBackend.NativeArchive, boundary!, saves!, interaction,
                logging.CreateLogger<DocumentRenditionSaveViewModel>(), picked?.Registration)
            { IsLocalSourceCurrent = initial is null ? null : () => initial.IsCurrent };
            var rows = await directories.ResolveSelectedAsync(target.Properties.Values.TypeId,
                [.. target.Properties.Persons.Select(person => person.PersonId)], token);
            initial?.RequireCurrent();
            window = new(model, target, logging, rows.Types, rows.Persons, nativeDirectories: true,
                directories: directories)
            { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
        }
        finally
        {
            if (window is not null) await window.CloseOwnedAsync(); else if (model is not null) await model.DisposeAsync(); else picked?.Registration.Dispose();
            if (model?.Result is null || model.Result.Phase is DocumentSavePhase.Completed or DocumentSavePhase.Aborted)
                foreach (var held in inputs) await ReleaseLocalSourceAsync(held);
        }
    }

    /// <summary>Cancels and observes the actual entry/owned windows; cancellation itself does not revoke committed effects.</summary>
    internal async Task CloseWindowsAsync()
    {
        foreach (var view in deletionWindows.ToArray()) await view.CloseOwnedAsync();
        foreach (var view in mutationWindows.ToArray()) await view.CloseOwnedAsync();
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
        await CloseRemainderWindowsAsync();
        if (imageDeletion is not null) await imageDeletion.DisposeAsync();
        if (archiveMutations is not null) await archiveMutations.DisposeAsync();
        if (saves is not null && !queueStopped) { await saves.DisposeAsync(); queueStopped = true; }
        await ReleaseUdcAsync();
        if (preparation is not null) await preparation.TransferNativeForShutdownAsync(journal!, durable!, CancellationToken.None);
        foreach (var held in retainedLocalSources.ToArray()) await ReleaseLocalSourceAsync(held);
        if (remainders is not null)
        {
            await remainders.TransferForShutdownAsync(CancellationToken.None);
            await remainders.DisposeAsync();
        }
        if (faxSources is not null) await faxSources.DisposeAsync();
        entryCancellation?.Dispose(); disposed = true;
    }
}

/// <summary>Internal controlled composition seam for actual editor-save entry/read/capture paths.</summary>
/// <remarks>Production omits this dependency and uses its original actor/access/archive pipeline.
/// Tests supply only fresh-read providers and the downstream capture consumer, never replace desktop entry methods.
/// It is not a native runtime fallback or a public command/configuration switch.</remarks>
internal sealed record NativeCopyCaptureProviders(Func<CancellationToken, Task<int>> ReadActor,
    DocumentEditingAccessService Access, Func<EditorArchiveSaveIntent, CancellationToken, Task> Continue)
{
    /// <summary>Test-only opt-in to observe the ordinary editor-save entry with the same controlled providers.</summary>
    internal bool IncludeNewSave { get; init; }
}
