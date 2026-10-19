using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Owns the complete standalone save/edit/view composition; no native database or desktop adapter is accepted.</summary>
/// <remarks>Factory opens one private namespace before exposure. Presentation borrows services and first drains
/// its own views on close. Dirty registry refusal preserves all dependencies; a later explicit decision permits
/// another close attempt. Successful shutdown drains queue/renderer/provider in order without deleting durable
/// journal, staging or canonical evidence. Full-page caches stay disabled; heavy work remains isolated.</remarks>
public sealed class StandDocumentSaveRuntime : IAsyncDisposable
{
    private readonly StandDocumentPageRenderer renderer;
    private readonly ILogger logger;
    private readonly DocumentSavePreparation preparation;
    private readonly IDocumentSaveJournal journal;
    private readonly IDocumentSaveStageVerifier staging;
    // One shared shutdown task protects cleanup ordering; a refused dirty close may be explicitly retried.
    private readonly object shutdownSync = new();
    private Task? shutdown;
    private bool disposed, dependenciesStopping;

    private StandDocumentSaveRuntime(SimulatorDocumentContext context, StandDocumentSaveBoundary boundary,
        ProcessEditingArtifactProvider artifacts, DocumentEditingOwnerRegistry owners, DocumentAcquisitionEditingOwners acquisitionOwners, DocumentEditingAccessService access,
        DocumentSaveCoordinator saves, DocumentSaveRemainders remainders, StandDocumentPageRenderer renderer, ILoggerFactory logging,
        DocumentSavePreparation preparation, IDocumentSaveJournal journal, IDocumentSaveStageVerifier staging)
    {
        Context = context; Boundary = boundary; Artifacts = artifacts; EditingOwners = owners; EditingAccess = access;
        AcquisitionEditingOwners = acquisitionOwners;
        Saves = saves; Remainders = remainders; this.renderer = renderer; logger = logging.CreateLogger<StandDocumentSaveRuntime>();
        this.preparation = preparation; this.journal = journal; this.staging = staging;
        CreationReview = new(boundary, logging.CreateLogger<DocumentCreationReviewService>());
        CreationTypes = new(boundary, logging.CreateLogger<DocumentCreationTypeService>());
        FaxCapture = new(boundary, logging.CreateLogger<DocumentFaxSaveCaptureService>());
        Content = new(boundary, boundary, renderer, logging.CreateLogger<DocumentContentCatalog>());
        ImageDeletion = new(boundary, logging.CreateLogger<DocumentImageDeletionService>(), owners);
        RemainderReplacement = new(context, remainders, access, boundary, saves, owners);
        FaxFixtures = new(context, boundary, artifacts, logging.CreateLogger<StandFaxAcquisitionFixtures>());
    }

    /// <summary>Exact private catalog provenance required by every stand document/image/target read.</summary>
    public SimulatorDocumentContext Context { get; }
    /// <summary>Whether early shutdown refusal leaves the save/recovery dependencies available for an explicit retry.</summary>
    public bool IsOperational { get { lock (shutdownSync) return !disposed && !dependenciesStopping; } }
    /// <summary>Current stand admission/file/required-completion and private directory authority; never a native provider.</summary>
    public StandDocumentSaveBoundary Boundary { get; }
    /// <summary>Borrowed private source/picker/codec adapter, owned by this runtime after editing and viewing drain.</summary>
    public ProcessEditingArtifactProvider Artifacts { get; }
    /// <summary>Shared standalone drafts; composition must resolve dirty state before runtime close.</summary>
    public DocumentEditingOwnerRegistry EditingOwners { get; }
    /// <summary>Actual source-GUID acquisition drafts, sharing parent close admission without synthetic archive keys.</summary>
    public DocumentAcquisitionEditingOwners AcquisitionEditingOwners { get; }
    /// <summary>Current source/signature/revision checks using only the stand property/content boundary.</summary>
    public DocumentEditingAccessService EditingAccess { get; }
    /// <summary>Whole-phase one-shot save/recovery queue; callers own their awaited tasks and view cancellation.</summary>
    public DocumentSaveCoordinator Saves { get; }
    /// <summary>Separately retained SavePart outputs; explicit resolution is required before provider shutdown.</summary>
    public DocumentSaveRemainders Remainders { get; }
    /// <summary>Fresh review/one second save/exact recovery for the same private stand source; native replacement remains gated.</summary>
    public DocumentSaveRemainderReplacement RemainderReplacement { get; }
    /// <summary>Current standalone image deletion and exact historical recovery; no physical deletion or native provider.</summary>
    public DocumentImageDeletionService ImageDeletion { get; }
    /// <summary>Current explicit creation facts and normalization/confirmation workflow for stand dialogs.</summary>
    public DocumentCreationReviewService CreationReview { get; }
    /// <summary>Current explicit fixture type defaults, without native directories or electronic-form capability.</summary>
    public DocumentCreationTypeService CreationTypes { get; }
    /// <summary>Read-only registered stand fax capture; it grants no source lease or saved-image authority.</summary>
    public DocumentFaxSaveCaptureService FaxCapture { get; }
    /// <summary>Explicit synthetic TIF/PDF acquisition provisioning; this runtime owns its finite queue/drain.</summary>
    public StandFaxAcquisitionFixtures FaxFixtures { get; }
    /// <summary>Lazy metadata/visible-page use case over operation-named canonical content; no full-page cache.</summary>
    public DocumentContentCatalog Content { get; }

    /// <summary>Assembles and initializes one explicit stand runtime under a finite startup deadline.</summary>
    /// <remarks>Caller owns the task; no presentation context is captured. No selected file is read and no save
    /// request is dispatched. Catalog creation is durable and is not rolled back by later startup failure.
    /// Only constructed temporary owners are drained on failure; no recursive root or evidence cleanup occurs.</remarks>
    public static async Task<StandDocumentSaveRuntime> OpenAsync(StandDocumentSaveRuntimeOptions options,
        ILoggerFactory logging, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(options); options.Validate(); ArgumentNullException.ThrowIfNull(logging);
        token.ThrowIfCancellationRequested();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        ProcessEditingArtifactProvider? provider = null; DocumentEditingOwnerRegistry? owners = null;
        DocumentAcquisitionEditingOwners? acquisitionOwners = null;
        DocumentSaveCoordinator? saves = null; StandDocumentPageRenderer? renderer = null;
        DocumentSaveRemainders? remainders = null;
        var logger = logging.CreateLogger<StandDocumentSaveRuntime>(); var watch = Stopwatch.StartNew();
        try
        {
            var artifacts = ProcessDocumentSaveArtifactStore.CreateDeferred(
                () => provider ?? throw new InvalidOperationException("Standalone provider is not composed."),
                options.WorkerExecutable, logging.CreateLogger<ProcessDocumentSaveArtifactStore>(), options.ArtifactRoot);
            var boundary = new StandDocumentSaveBoundary(options.WorkerExecutable, artifacts, logging,
                options.ActorId, options.ArchiveId, options.StandRoot, options.Directory, options.CatalogRoot, options.Fault);
            provider = new(options.EditingWorkspaceRoot, options.WorkerExecutable, boundary,
                logging.CreateLogger<ProcessEditingArtifactProvider>(), options.SourceCodePage, boundary);
            var context = await boundary.InitializeAsync(linked.Token).ConfigureAwait(false);
            var properties = new DocumentPropertyService(boundary.Properties, logging.CreateLogger<DocumentPropertyService>());
            var access = new DocumentEditingAccessService(properties, boundary, logging.CreateLogger<DocumentEditingAccessService>());
            var factory = new DocumentEditingSessionFactory(access, provider, provider, provider, boundary,
                logging.CreateLogger<DocumentEditingSessionFactory>(), logging.CreateLogger<DocumentEditingSession>(),
                fullPageCacheOptions: new DocumentFullPageCacheOptions(Enabled: false));
            owners = new(factory, logging.CreateLogger<DocumentEditingOwnerRegistry>());
            boundary.ConfigureEditingRegistry(owners);
            var acquisitionFactory = new DocumentAcquisitionEditingSessionFactory(boundary, boundary, provider, provider, provider, boundary,
                logging.CreateLogger<DocumentAcquisitionEditingSessionFactory>(), logging.CreateLogger<DocumentEditingSession>());
            acquisitionOwners = new(owners, acquisitionFactory, logging.CreateLogger<DocumentAcquisitionEditingOwners>());
            owners.ConfigureAcquisitionOwners(acquisitionOwners);
            boundary.ConfigureAcquisitionEditingOwners(acquisitionOwners);
            var staging = new StandDocumentSaveStaging(artifacts, options.WorkerExecutable,
                logging.CreateLogger<StandDocumentSaveStaging>(), options.ArchiveId, options.StandRoot);
            var journal = new ProcessDocumentSaveJournal(options.WorkerExecutable,
                logging.CreateLogger<ProcessDocumentSaveJournal>(), options.JournalRoot);
            remainders = new DocumentSaveRemainders(journal, logging.CreateLogger<DocumentSaveRemainders>(), provider, provider, boundary);
            await remainders.RestoreAsync(linked.Token).ConfigureAwait(false);
            var preparation = new DocumentSavePreparation(provider, provider, logging.CreateLogger<DocumentSavePreparation>(), owners, remainders, boundary, acquisitionOwners);
            saves = new(boundary, preparation, staging, journal, boundary, boundary, new StandFollowUps(context),
                logging.CreateLogger<DocumentSaveCoordinator>());
            renderer = new(boundary, context, provider, logging.CreateLogger<StandDocumentPageRenderer>());
            linked.Token.ThrowIfCancellationRequested();
            var runtime = new StandDocumentSaveRuntime(context, boundary, provider, owners, acquisitionOwners, access, saves, remainders, renderer, logging,
                preparation, journal, staging);
            try { logger.LogInformation("Standalone save runtime opened in {ElapsedMs} ms", watch.ElapsedMilliseconds); } catch { }
            return runtime;
        }
        catch
        {
            if (saves is not null) await ObserveCleanupAsync(() => saves.DisposeAsync(), logger).ConfigureAwait(false);
            if (remainders is not null) await ObserveCleanupAsync(() => remainders.DisposeAsync(), logger).ConfigureAwait(false);
            if (owners is not null) await ObserveCleanupAsync(() => owners.DisposeAsync(), logger).ConfigureAwait(false);
            if (acquisitionOwners is not null) await ObserveCleanupAsync(() => acquisitionOwners.DisposeAsync(), logger).ConfigureAwait(false);
            if (renderer is not null) await ObserveCleanupAsync(() => renderer.DisposeAsync(), logger).ConfigureAwait(false);
            if (provider is not null) await ObserveCleanupAsync(() => provider.DisposeAsync(), logger).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Drains after presentation close; a dirty registry refusal leaves the save/provider/renderer usable for an explicit decision.</summary>
    public ValueTask DisposeAsync()
    {
        lock (shutdownSync)
        {
            if (shutdown is { IsCompleted: true } && !disposed && !dependenciesStopping) shutdown = null;
            return new(shutdown ??= Task.Run(DrainAsync));
        }
    }

    /// <summary>Closes clean/resolved drafts before stopping queue and technical dependencies; no durable files are removed.</summary>
    private async Task DrainAsync()
    {
        var watch = Stopwatch.StartNew();
        await preparation.TransferStandSubsetsForShutdownAsync(journal, staging, CancellationToken.None).ConfigureAwait(false);
        await Remainders.TransferForShutdownAsync(CancellationToken.None).ConfigureAwait(false);
        await EditingOwners.DisposeAsync().ConfigureAwait(false);
        lock (shutdownSync) dependenciesStopping = true;
        var failures = new List<Exception>();
        try { await AcquisitionEditingOwners.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await FaxFixtures.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await ImageDeletion.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await Saves.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        await Remainders.TransferForShutdownAsync(CancellationToken.None).ConfigureAwait(false);
        try { await Remainders.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await renderer.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await Artifacts.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try
        {
            logger.LogInformation("Standalone save runtime closed with {Outcome} in {ElapsedMs} ms",
            failures.Count == 0 ? "Completed" : "Incomplete", watch.ElapsedMilliseconds);
        }
        catch { }
        if (failures.Count != 0) throw new DocumentContentException("Освобождение рабочих файлов стенда завершено не полностью.");
        lock (shutdownSync) disposed = true;
    }

    /// <summary>Observes startup cleanup failure without replacing the original error or exposing private exception messages.</summary>
    private static async Task ObserveCleanupAsync(Func<ValueTask> cleanup, ILogger logger)
    {
        try { await cleanup().ConfigureAwait(false); }
        catch (Exception error) { try { logger.LogWarning("Standalone startup cleanup failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }

    /// <summary>Explicitly unavailable native continuation; stand completion is never projected into native IDs/settings/actions.</summary>
    private sealed class StandFollowUps(SimulatorDocumentContext origin) : IDocumentSaveFollowUps
    {
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.DestinationOrigin != origin || request.ActorId != origin.ActorId ||
                completion.Backend != DocumentSaveBackend.SimulatorArchive || !completion.IsComplete ||
                completion.OperationId != request.OperationId || completion.Required != request.Required)
                return Task.FromResult<ImmutableArray<DocumentSaveIssue>>([DocumentSaveIssue.InvalidReceipt]);
            return Task.FromResult<ImmutableArray<DocumentSaveIssue>>(request.PostSave is null ? [] : [DocumentSaveIssue.CapabilityUnavailable]);
        }
    }
}
