using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading.Channels;
using DocView.Application.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Single owner of a private editing graph, its operation queue and all source artifact leases.</summary>
/// <remarks>Created by archive/acquisition factories after authorized preparation/recheck. Every mutation,
/// including undo/redo/import, rechecks the actual source authority. Acquisitions have no archive metadata
/// baseline and cannot use archive-only stamp/save contracts. Revocation/conflict freezes further actions
/// but retains the draft for explicit discard/reconciliation. One owned consumer runs away from the UI,
/// preserving accepted request order; no timers except finite dependency deadlines and no detached tasks.
/// Eight waiting slots bound backpressure: overflow returns Busy immediately. Cancellation before apply
/// prevents mutation; after apply the actual Applied result survives cancellation/cleanup trouble.
/// Dispose closes admission, cancels dependencies, completes all accepted requests and drains the consumer
/// before disposing leases. Artifact adapters must have finite cancellation/cleanup contracts.
/// Checkpoint adoption requires a registry-minted exact preparation and independently verified native completion.</remarks>
public sealed partial class DocumentEditingSession : IAsyncDisposable
{
    /// <summary>Maximum retained initial/imported artifacts, including references in both history branches.</summary>
    public const int MaximumArtifacts = 16;
    /// <summary>Maximum waiting operations; one additional operation can be executing.</summary>
    public const int QueueCapacity = 8;
    private DocumentEditingAccess? access;
    private readonly IDocumentEditingSourceAuthority sourceAuthority;
    private readonly IEditingArtifactProvider provider;
    private readonly IEditingArtifactRenderer renderer;
    private readonly IEditingArtifactAnnotationReader annotations;
    private readonly IEditingAnnotationAuthorReader authors;
    private readonly ILogger<DocumentEditingSession> logger;
    private readonly DocumentEditingState graph;
    private readonly EditingRenditionCache renditionCache;
    private readonly Guid renditionOwner = Guid.NewGuid();
    private static readonly EditingAnnotationView AllAnnotations = new();
    private DocumentEditingSnapshot? capturedGraph;
    private readonly Dictionary<Guid, IEditingArtifactLease> artifacts = [];
    private readonly Guid? borrowedInitialSource;
    private readonly Channel<Pending> queue = Channel.CreateBounded<Pending>(new BoundedChannelOptions(QueueCapacity)
    { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    private readonly CancellationTokenSource lifetime = new();
    private readonly CancellationToken lifetimeToken;
    private readonly TimeSpan operationTimeout;
    private readonly Task consumer;
    private readonly DocumentEditingNotifications notifications;
    private DocumentEditingAvailability availability = DocumentEditingAvailability.Available;
    private int closing;
    // Concurrent disposal callers must observe the same fully drained cleanup, rather than only an admission flag.
    private readonly object shutdownSync = new();
    private Task? shutdown;

    /// <summary>Actual archived baseline shared by archive views; acquisition sessions expose AcquisitionSource instead.</summary>
    /// <exception cref="DocumentSaveOperationException">This session has an unarchived acquisition authority.</exception>
    public DocumentEditingAccess Baseline => access ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
    /// <summary>Original actual unarchived fax source; no document/image/property baseline exists for this session.</summary>
    public AcquiredFaxDocumentSaveSource? AcquisitionSource => sourceAuthority.Acquisition;
    /// <summary>Owner lifetime for borrowed renderer/ViewModel requests; only the registry/session may cancel or dispose it.</summary>
    public CancellationToken Lifetime => lifetimeToken;
    /// <summary>Detached clean opening state; later state is read through the same owned queue.</summary>
    public DocumentEditingViewSnapshot InitialState { get; }

    /// <summary>Transfers a validated prepared lease into a queue-owned graph; only the factory calls this constructor.</summary>
    internal DocumentEditingSession(DocumentEditingAccess access, IEditingArtifactLease source, DocumentEditingAccessService authorization,
        IEditingArtifactProvider provider, IEditingArtifactRenderer renderer, IEditingArtifactAnnotationReader annotations,
        IEditingAnnotationAuthorReader authors, ILogger<DocumentEditingSession> logger, TimeSpan operationTimeout, EditingRenditionCache renditionCache)
        : this(new ArchivedEditingSourceAuthority(access, authorization), source, provider, renderer, annotations, authors, logger, operationTimeout, renditionCache)
    { }

    /// <summary>Transfers an actual inspected source into the shared page engine under its distinct current authority.</summary>
    /// <remarks>Only source factories call this off the UI. Archive-only stamp/save rejects acquisitions; no
    /// baseline is fabricated. All leases/queues/history/notifications retain the existing single ownership.</remarks>
    internal DocumentEditingSession(IDocumentEditingSourceAuthority sourceAuthority, IEditingArtifactLease source,
        IEditingArtifactProvider provider, IEditingArtifactRenderer renderer, IEditingArtifactAnnotationReader annotations,
        IEditingAnnotationAuthorReader authors, ILogger<DocumentEditingSession> logger, TimeSpan operationTimeout, EditingRenditionCache renditionCache,
        bool ownsInitialSource = true, IReadOnlyDictionary<int, int>? initialPageRotations = null)
    {
        ValidateArtifact(source);
        this.sourceAuthority = sourceAuthority ?? throw new ArgumentNullException(nameof(sourceAuthority));
        borrowedInitialSource = ownsInitialSource ? null : source.Id;
        access = sourceAuthority.ArchiveAccess;
        if ((access is not null ? 1 : 0) + (sourceAuthority.Acquisition is not null ? 1 : 0) +
            (sourceAuthority.LocalSourceId is { } id && id != Guid.Empty ? 1 : 0) != 1)
            throw new ArgumentException("Exactly one actual editing authority is required.");
        this.provider = provider; this.renderer = renderer;
        this.annotations = annotations; this.authors = authors; this.logger = logger;
        this.renditionCache = renditionCache;
        this.operationTimeout = operationTimeout;
        lifetimeToken = lifetime.Token;
        var initialPages = CreatePages(source, Enumerable.Range(0, source.NativePages.Length));
        if (initialPageRotations is not null)
        {
            if (initialPageRotations.Any(x => x.Key < 0 || x.Key >= source.NativePages.Length || x.Value is < 0 or > 3))
                throw new ArgumentException("Invalid captured source rotations.");
            initialPages = [.. initialPages.Select(page => page with { Transform = page.Transform.Rotate(initialPageRotations.GetValueOrDefault(page.SourcePageIndex)) })];
        }
        graph = new(initialPages, source.PreferredOutput);
        artifacts.Add(source.Id, source); InitialState = Capture();
        thumbnailSource = source.Id;
        notifications = new(InitialState);
        // This owned worker offloads potentially large metadata batches and then awaits genuinely asynchronous ports.
        consumer = Task.Run(ConsumeAsync);
    }

    /// <summary>Registers a bounded borrowed view observer without exposing graph mutation or resource ownership.</summary>
    internal DocumentEditingSubscription Subscribe() => notifications.Subscribe();

    /// <summary>Submits an immutable typed action; the returned task observes its real apply/cancellation outcome.</summary>
    /// <remarks>Never waits for queue capacity and does not invoke providers on the caller thread.
    /// Queue waiting counts toward the operation deadline. Accepted cancellation completes when the consumer
    /// reaches that request; the finite running dependency deadline bounds the preceding request.
    /// Caller owns/awaits this task. Rejected requests own no source resources and mutate nothing.</remarks>
    public Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Volatile.Read(ref closing) != 0) return Task.FromResult(new EditingRequestResult(EditingRequestOutcome.Closed));
        if (token.IsCancellationRequested) return Task.FromResult(new EditingRequestResult(EditingRequestOutcome.Cancelled));
        var pending = new Pending(request, token, lifetimeToken, request switch
        {
            InsertEditingPages => TimeSpan.FromMinutes(2),
            ReadEditingAnnotationGroups => TimeSpan.FromMinutes(2),
            PrepareEditingOutput => TimeSpan.FromMinutes(5),
            CaptureEditingOutputCopy => TimeSpan.FromMinutes(5),
            PrepareEditingSave or PrepareEditingDownload => TimeSpan.FromMinutes(5),
            _ => operationTimeout
        });
        if (queue.Writer.TryWrite(pending)) return pending.Completion.Task;
        pending.Dispose();
        return Task.FromResult(new EditingRequestResult(Volatile.Read(ref closing) == 0 ? EditingRequestOutcome.Busy : EditingRequestOutcome.Closed));
    }

    /// <summary>Processes accepted actions in order and completes every request, including queued shutdown cancellations.</summary>
    private async Task ConsumeAsync()
    {
        using var backgroundRoute = DatabaseActivity.RoutePanel(this, "Background");
        try
        {
            await foreach (var pending in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                // The actor predates its callers: channel delivery does not carry their AsyncLocal route.
                // Capture at admission and restore per request, including cancellation and provider cleanup.
                using var panelRoute = pending.PanelOwner is { } panel ? DatabaseActivity.RoutePanel(panel) : DatabaseActivity.RoutePanel(pending, "Background");
                EditingRequestResult result = new(EditingRequestOutcome.Failed, Error: "Не удалось выполнить действие редактора.");
                try { result = await ProcessAsync(pending).ConfigureAwait(false); }
                catch (Exception error)
                {
                    try { logger.LogError("Editing consumer rejected a request after {ExceptionType}", error.GetType().Name); } catch { }
                }
                finally
                {
                    // Even a faulty publication/log sink cannot strand this already accepted producer task.
                    try
                    {
                        var current = notifications.Current;
                        bool passiveThumbnail = pending.Request is PrepareEditingThumbnails or RenderEditingPage { Purpose: DocumentRenderPurpose.Thumbnail };
                        result = passiveThumbnail && result.State == current.State && !current.IsClosed && Volatile.Read(ref closing) == 0
                            ? result with { StateVersion = current.Version }
                            : notifications.Publish(result, Volatile.Read(ref closing) != 0);
                    }
                    finally { pending.Completion.TrySetResult(result); pending.Dispose(); }
                }
            }
        }
        finally
        {
            // A fatal loop failure must never strand producers waiting for an unobserved completion.
            Interlocked.Exchange(ref closing, 1); queue.Writer.TryComplete();
            renditionCache.RemoveOwner(renditionOwner);
            while (queue.Reader.TryRead(out var pending))
            { pending.Completion.TrySetResult(new(EditingRequestOutcome.Closed)); pending.Dispose(); }
            notifications.Complete();
        }
    }

    /// <summary>Rechecks permission, applies a complete validated domain delta, then retires unreferenced imported sources.</summary>
    private async Task<EditingRequestResult> ProcessAsync(Pending pending)
    {
        using var activeDeadline = pending.ActivateDeadline();
        var watch = Stopwatch.StartNew(); var operationId = Guid.NewGuid(); string outcome = "Failed";
        var scopeValues = new Dictionary<string, object>
        {
            ["OperationId"] = operationId,
            ["Operation"] = "Editing." + pending.Request.GetType().Name
        };
        if (access is { } archived)
        { scopeValues["DocumentId"] = archived.Image.DocumentId; scopeValues["ImageId"] = archived.Image.ImageId; }
        else scopeValues["SourceId"] = sourceAuthority.LocalSourceId ?? sourceAuthority.Acquisition!.SourceId;
        using var scope = logger.BeginScope(scopeValues);
        logger.LogDebug("Editing action started: {Action}", pending.Request.GetType().Name);
        try
        {
            pending.Token.ThrowIfCancellationRequested();
            if (pending.Request is ReadEditingState) { outcome = "Unchanged"; return new(EditingRequestOutcome.Unchanged, Capture()); }
            if (pending.Request is BeginRemainderReplacementFence beginFence) return await BeginRemainderFenceAsync(beginFence, pending.Token).ConfigureAwait(false);
            if (pending.Request is EndRemainderReplacementFence endFence) return await EndRemainderFenceAsync(endFence, pending.Token).ConfigureAwait(false);
            if (remainderFence is not null && pending.Request is not (RenderEditingPage or PrepareEditingThumbnails or RevalidateEditing))
                return new(EditingRequestOutcome.Busy, Capture(), "Сохранение остатка ещё выполняется. Черновик сохранён.");
            if (remainderSourceStale && pending.Request is not (RenderEditingPage or PrepareEditingThumbnails or CloseEditingOwner))
                return new(EditingRequestOutcome.Unavailable, Capture(), "Исходное изображение заменено или требует проверки. Черновик сохранён.");
            if (pending.Request is AdoptSavedArchiveBaseline saved) return await AdoptSavedArchiveBaselineAsync(saved, pending.Token).ConfigureAwait(false);
            if (pending.Request is IEditingRevisionRequest { ExpectedRevision: < 0 }) throw new ArgumentException("Invalid editing revision.");
            if (pending.Request is IEditingRevisionRequest requested && requested.ExpectedRevision != graph.Revision)
            { outcome = "StateChanged"; return new(EditingRequestOutcome.StateChanged, Capture()); }
            if (pending.Request is CloseEditingOwner close)
            {
                var current = Capture();
                if (close.ExpectedRevision < 0 || current.Graph.Revision != close.ExpectedRevision)
                { outcome = "StateChanged"; return new(EditingRequestOutcome.StateChanged, current); }
                if (current.Graph.IsDirty && !close.DiscardDraft)
                { outcome = "DraftDecisionRequired"; return new(EditingRequestOutcome.DraftDecisionRequired, current); }
                // This queue position is the close point. Later queued actions complete Closed rather than mutating a discarded draft.
                Interlocked.Exchange(ref closing, 1); queue.Writer.TryComplete();
                renditionCache.RemoveOwner(renditionOwner);
                try { await lifetime.CancelAsync().ConfigureAwait(false); }
                catch (Exception error) { logger.LogWarning("Editing close cancellation failed with {ExceptionType}", error.GetType().Name); }
                outcome = "Closed"; return new(EditingRequestOutcome.Closed, current);
            }
            if (pending.Request is CommitEditingStamp stamp)
            {
                var stamped = await CommitStampAsync(stamp, pending.Token).ConfigureAwait(false);
                outcome = stamped.StampCommit?.Outcome.ToString() ?? stamped.Outcome.ToString(); return stamped;
            }
            if (availability != DocumentEditingAvailability.Available)
            { await InvalidatePreparedOutputAsync().ConfigureAwait(false); outcome = "Unavailable"; return new(EditingRequestOutcome.Unavailable, Capture(), AvailabilityMessage()); }
            if (pending.Request is PrepareEditingThumbnails preparing)
            {
                await PrepareThumbnailRotationsAsync(preparing, pending.Token).ConfigureAwait(false);
                outcome = "ThumbnailPrepared"; return new(EditingRequestOutcome.Unchanged, Capture());
            }
            bool thumbnail = pending.Request is RenderEditingPage { Purpose: DocumentRenderPurpose.Thumbnail };
            if (pending.Request is RevalidateEditing { RefreshThumbnails: true }) { if (!savedSourceRotationsFrozen) thumbnailRotations.Clear(); renditionCache.RemoveThumbnails(renditionOwner); }
            bool previewRead = pending.Request is RenderEditingPage { Purpose: DocumentRenderPurpose.Page };
            var check = thumbnail || previewRead && access is not null ? availability : previewRead
                ? await sourceAuthority.RecheckForPreviewAsync(pending.Token).ConfigureAwait(false)
                : await sourceAuthority.RecheckAsync(pending.Token).ConfigureAwait(false);
            pending.Token.ThrowIfCancellationRequested();
            if (check != DocumentEditingAvailability.Available)
            {
                availability = check; outcome = "Unavailable";
                await InvalidatePreparedOutputAsync().ConfigureAwait(false);
                logger.LogWarning("Editing baseline frozen: {Availability}", availability);
                return new(EditingRequestOutcome.Unavailable, Capture(), AvailabilityMessage());
            }
            bool applied;
            if(pending.Request is RevalidateEditing { RefreshThumbnails: true } && access is not null && !savedSourceRotationsFrozen)
                InstallDisplayRotations(await sourceAuthority.ReadDisplayRotationsAsync(pending.Token).ConfigureAwait(false));
            if (pending.Request is ReadEditingStampCrop stampCrop)
            {
                var bmp = await ReadStampCropAsync(stampCrop, pending.Token).ConfigureAwait(false);
                outcome = "CapturedStampCrop";
                return new(EditingRequestOutcome.Unchanged, Capture()) { StampCrop = bmp };
            }
            if (pending.Request is PrepareEditingDownload download)
            {
                var output = await PrepareDownloadOutputAsync(download.Owner, pending.Token).ConfigureAwait(false);
                outcome = "PreparedDownload";
                return new(EditingRequestOutcome.Unchanged, Capture()) { DownloadPrepared = output };
            }
            if (pending.Request is CaptureEditingOutputCopy copy)
            {
                if (provider is not IEditingArtifactOutputPreparer outputPreparer || copy.Pages.IsDefault)
                    throw new DocumentContentException("Подготовка копии редактора недоступна.");
                var currentGraph = Capture().Graph;
                var selected = DocumentSaveGraphPolicy.Capture(currentGraph, new DocumentSaveSelection(currentGraph.Format, copy.Pages, []));
                IEditingArtifactLease? copied = await outputPreparer.PrepareNativeOutputAsync(selected, artifacts.Values.ToImmutableArray(), pending.Token).ConfigureAwait(false);
                try
                {
                    var confirmed = await sourceAuthority.RecheckAsync(pending.Token).ConfigureAwait(false); pending.Token.ThrowIfCancellationRequested();
                    if (confirmed != DocumentEditingAvailability.Available) throw new DocumentContentException("Редакция изображения недоступна.");
                    var captured = new EditingOutputCopyCapture(copied, Subscribe(), currentGraph.Revision); copied = null;
                    return new(EditingRequestOutcome.Unchanged, Capture()) { OutputCopy = captured };
                }
                finally { if (copied is not null) await copied.DisposeAsync().ConfigureAwait(false); }
            }
            if (pending.Request is PrepareEditingSave save)
            {
                var output = await PrepareSaveOutputAsync(save, pending.Token).ConfigureAwait(false);
                outcome = "PreparedSave";
                return new(EditingRequestOutcome.Unchanged, Capture()) { SavePrepared = output };
            }
            if (pending.Request is ReadEditingAnnotationGroups)
            {
                var groups = await ReadAnnotationGroupsAsync(pending.Token).ConfigureAwait(false);
                outcome = "Unchanged";
                return new(EditingRequestOutcome.Unchanged, Capture()) { AnnotationGroups = groups };
            }
            if (pending.Request is PrepareEditingOutput)
            {
                var prepared = await PrepareOutputAsync(pending.Token).ConfigureAwait(false);
                outcome = prepared is null ? "Unavailable" : "Prepared";
                return new(prepared is null ? EditingRequestOutcome.Unavailable : EditingRequestOutcome.Unchanged, Capture(),
                    prepared is null ? AvailabilityMessage() : null, Prepared: prepared);
            }
            if (pending.Request is RenderEditingPage render)
            {
                var rendered = await RenderAsync(render, pending.Token).ConfigureAwait(false);
                if (rendered is null) await InvalidatePreparedOutputAsync().ConfigureAwait(false);
                outcome = rendered is null ? "Unavailable" : "Unchanged";
                return new(rendered is null ? EditingRequestOutcome.Unavailable : EditingRequestOutcome.Unchanged, Capture(),
                    rendered is null ? AvailabilityMessage() : null, Rendered: rendered);
            }
            if (pending.Request is ReadEditingAnnotations inspect)
                applied = await InspectAnnotationsAsync(inspect, pending.Token).ConfigureAwait(false);
            else if (pending.Request is AddEditingAnnotation or EditEditingAnnotation)
                applied = await EditAnnotationAsync(pending.Request, pending.Token).ConfigureAwait(false);
            else if (pending.Request is InsertEditingPages import)
                applied = await InsertAsync(import, pending.Token).ConfigureAwait(false);
            else
            {
                // No await separates the final cancellation check from the all-or-nothing metadata mutation.
                pending.Token.ThrowIfCancellationRequested(); applied = Apply(pending.Request);
            }
            // The apply point has passed. Cleanup cancellation cannot turn an actual mutation into Cancelled.
            if (preparedOutput is { } previous && previous.Descriptor.GraphRevision != graph.Revision)
                await InvalidatePreparedOutputAsync().ConfigureAwait(false);
            await RetireUnusedAsync().ConfigureAwait(false);
            outcome = applied ? "Applied" : "Unchanged";
            return new(applied ? EditingRequestOutcome.Applied : EditingRequestOutcome.Unchanged, Capture());
        }
        catch (OperationCanceledException) when (pending.Token.IsCancellationRequested)
        {
            var result = lifetimeToken.IsCancellationRequested ? EditingRequestOutcome.Closed :
                pending.Caller.IsCancellationRequested ? EditingRequestOutcome.Cancelled : EditingRequestOutcome.TimedOut;
            outcome = result.ToString(); return new(result, Capture());
        }
        catch (DocumentSaveOperationException error)
        { outcome = "SavePreparationRejected"; return new(EditingRequestOutcome.Failed, Capture()) { SaveIssue = error.Issue }; }
        catch (Exception error) when (pending.Request is RenderEditingPage { Purpose: DocumentRenderPurpose.Thumbnail } &&
            error is ThumbnailRenderException or InvalidDataException or NotSupportedException)
        {
            outcome = "ThumbnailRefused";
            var failure = EditingThumbnailFailure.Classify(error);
            try { logger.LogWarning("Editing thumbnail refused with {FailureCode}, terminal {Terminal}, artifact wide {ArtifactWide}",
                failure.Code, failure.Terminal, failure.ArtifactWide); } catch { }
            if (failure.ArtifactWide) renditionCache.RemoveOwner(renditionOwner);
            return new(EditingRequestOutcome.Failed, Capture(), "Не удалось загрузить базовую миниатюру.") { ThumbnailFailure = failure };
        }
        catch (ArgumentException)
        { outcome = "Invalid"; return new(EditingRequestOutcome.Failed, Capture(), "Недопустимые параметры действия или страницы."); }
        catch (TimeoutException)
        { outcome = "TimedOut"; return new(EditingRequestOutcome.TimedOut, Capture(), "Превышено время обработки страницы; черновик сохранён."); }
        catch (DocumentContentException error)
        {
            if (availability != DocumentEditingAvailability.Available)
            { await InvalidatePreparedOutputAsync().ConfigureAwait(false); outcome = "Unavailable"; return new(EditingRequestOutcome.Unavailable, Capture(), AvailabilityMessage()); }
            outcome = "Failed"; return new(EditingRequestOutcome.Failed, Capture(), error.Message);
        }
        catch (Exception error)
        {
            logger.LogWarning("Editing action failed with {ExceptionType}", error.GetType().Name);
            if (availability != DocumentEditingAvailability.Available)
            { await InvalidatePreparedOutputAsync().ConfigureAwait(false); outcome = "Unavailable"; return new(EditingRequestOutcome.Unavailable, Capture(), AvailabilityMessage()); }
            return new(EditingRequestOutcome.Failed, Capture(), "Не удалось подготовить или выполнить действие. Черновик сохранён.");
        }
        finally { try { logger.LogInformation("Editing action ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); } catch { } }
    }

    /// <summary>Renders the exact included page while the queue owns its lease, then rechecks permission before returning pixels.</summary>
    private async Task<EditingRenderedPage?> RenderAsync(RenderEditingPage request, CancellationToken token)
    {
        if (request.Page == Guid.Empty || request.ExpectedRevision < 0 || request.MaxWidth is < 1 or > PageProtocol.MaxDimension ||
            request.MaxHeight is < 1 or > PageProtocol.MaxDimension || !Enum.IsDefined(request.Purpose)) throw new ArgumentException("Invalid editing render request.");
        var current = Capture().Graph; var page = current.Pages.FirstOrDefault(value => value.Id == request.Page);
        if (page is null || !page.IsIncluded || !artifacts.TryGetValue(page.ArtifactId, out var artifact))
            throw new ArgumentException("Editing page is unavailable.");
        if (request.SourceRegion is { } region && (request.Purpose != DocumentRenderPurpose.Page ||
            !page.Geometry.AllowsCrop(region) || region.Intersect(page.Crop) != region))
            throw new ArgumentException("Detail region is outside the current page crop.");
        var renditionPage = request.SourceRegion is { } sourceRegion ? page with { Crop = sourceRegion } : page;
        renditionPage = await ThumbnailRenditionAsync(renditionPage, current.Revision, token).ConfigureAwait(false);
        var annotationView = request.AnnotationView ?? AllAnnotations; annotationView.Validate();
        var key = renditionCache.Capture(renditionOwner, request, annotationView, renditionPage);
        bool reusable = key is not null && renderer is IEditingArtifactCacheValidator validator &&
            await validator.IsCacheSourceCurrentAsync(artifact, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        PageFrame? frame = null; string cacheOutcome = key is null ? "Disabled" : reusable ? "Miss" : "UnsupportedEvidence";
        if (key is { } captured)
        {
            if (reusable && !request.ForceRefresh && renditionCache.TryGet(captured, out frame)) cacheOutcome = "Hit";
            if (!reusable) renditionCache.Remove(captured);
        }
        frame ??= request.Purpose == DocumentRenderPurpose.Thumbnail
            ? renderer is IEditingThumbnailArtifactRenderer thumbnails
                ? await thumbnails.RenderThumbnailAsync(artifact, renditionPage, request.MaxWidth, request.MaxHeight, token).ConfigureAwait(false)
                : throw new NotSupportedException("Base-only thumbnail rendering is unavailable.")
            : await renderer.RenderAsync(artifact, renditionPage, current.Annotations?.GetValueOrDefault(page.Id), annotationView,
                request.MaxWidth, request.MaxHeight, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var confirmed = request.Purpose == DocumentRenderPurpose.Thumbnail || access is not null ? availability : await sourceAuthority.RecheckPreviewPublicationAsync(token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
        if (confirmed != DocumentEditingAvailability.Available)
        { availability = confirmed; renditionCache.RemoveOwner(renditionOwner); return null; }
        if (frame is null || frame.Width < 1 || frame.Height < 1 || frame.Width > request.MaxWidth || frame.Height > request.MaxHeight ||
            (long)frame.Width * frame.Height > PageProtocol.MaxPixels || frame.Pixels is null || frame.Pixels.Length != (long)frame.Width * frame.Height * 4 ||
            frame.PageCount != artifact.NativePages.Length || request.Purpose == DocumentRenderPurpose.Thumbnail && frame.Purpose != PageRenderPurpose.Thumbnail)
            throw new InvalidDataException("Invalid editing frame or layer policy.");
        if (reusable && key is { } accepted && cacheOutcome != "Hit") renditionCache.Put(accepted, frame);
        var stats = renditionCache.Stats(request.Purpose);
        EditingRenderEvents.Cache(logger, cacheOutcome, request.Purpose.ToString(), request.MaxWidth, request.MaxHeight, stats.Count, stats.Bytes);
        return new(page.Id, current.Revision, current.Pages.Count(value => value.IsIncluded),
            renditionPage.Transform.OutputGeometry(renditionPage.Geometry, renditionPage.Crop), frame)
        { SourceRegion = request.SourceRegion };
    }

    /// <summary>Typed dispatch contains all domain mutation calls; no UI event can inject arbitrary graph callbacks.</summary>
    private bool Apply(EditingRequest request) => request switch
    {
        RevalidateEditing => false,
        RotateEditingPages action => graph.Rotate(Selection(action.Pages), action.ClockwiseQuarterTurns),
        FlipEditingPagesHorizontal action => graph.FlipHorizontal(Selection(action.Pages)),
        FlipEditingPagesVertical action => graph.FlipVertical(Selection(action.Pages)),
        CropEditingPage action => graph.Crop(action.Page, action.Crop),
        UncropEditingPages action => graph.Uncrop(Selection(action.Pages)),
        DeleteEditingPages action => graph.Delete(Selection(action.Pages)),
        RestoreEditingPages action => graph.Restore(Selection(action.Pages)),
        ShiftEditingPage action => graph.Shift(action.Page, action.Direction),
        ColorEditingPages action => graph.SetColor(Selection(action.Pages), action.Color),
        ChangeEditingOutput action => graph.SetOutputFormat(action.Format),
        ApplyEditingOutputOptions action => graph.ApplyOutputOptions(Selection(action.Pages), action.Options),
        ChangeEditingAnnotationOutput action => graph.SetAnnotationOutput(Selection(action.Pages), action.Output),
        ChangeEditingStampOutput action => graph.SetStampOutput(Selection(action.Pages), action.Output),
        MoveEditingAnnotation action => MoveAnnotation(action),
        RemoveEditingAnnotations action => graph.RemoveAnnotations(action.Page, AnnotationSelection(action.Marks)),
        UndoEditing => graph.Undo(),
        RedoEditing => graph.Redo(),
        _ => throw new ArgumentException("Unknown editing request.", nameof(request))
    };

    /// <summary>Prepares only one imported source, rechecks after inspection and transfers ownership only at graph apply.</summary>
    private async Task<bool> InsertAsync(InsertEditingPages request, CancellationToken token)
    {
        if (request.Source is null || request.Source.Id == Guid.Empty || request.SourceIndices.IsDefault ||
            request.SourceIndices.Length > DocumentEditingState.MaximumPages) throw new ArgumentException("Invalid import selection.");
        if (artifacts.Count >= MaximumArtifacts) throw new DocumentContentException("Достигнут предел исходных файлов редактора.");
        IEditingArtifactLease? imported = await provider.OpenImportAsync(request.Source, token).ConfigureAwait(false);
        try
        {
            if (artifacts.Values.Any(owned => ReferenceEquals(owned, imported)))
            { imported = null; throw new InvalidDataException("Provider returned an already owned lease."); }
            ValidateArtifact(imported); token.ThrowIfCancellationRequested();
            if (artifacts.ContainsKey(imported.Id)) throw new InvalidDataException("Duplicate artifact identity.");
            var check = await sourceAuthority.RecheckAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (check != DocumentEditingAvailability.Available)
            { availability = check; throw new DocumentContentException("Источник изменён во время подготовки импорта."); }
            IEnumerable<int> indices = request.SourceIndices.IsEmpty ? Enumerable.Range(0, imported.NativePages.Length) : request.SourceIndices;
            var added = CreatePages(imported, indices);
            // Register the lease before mutation; if validation rejects the graph, finally releases only this new lease.
            artifacts.Add(imported.Id, imported);
            bool applied;
            try { token.ThrowIfCancellationRequested(); applied = graph.Insert(added, request.Before); }
            catch { artifacts.Remove(imported.Id); throw; }
            imported = null; return applied;
        }
        finally { if (imported is not null) await imported.DisposeAsync().ConfigureAwait(false); }
    }

    /// <summary>Releases no-longer-referenced imports after redo reset/history eviction, retaining failed leases for close cleanup.</summary>
    private async Task RetireUnusedAsync()
    {
        var referenced = graph.ReferencedArtifacts();
        foreach (var pair in artifacts.Where(pair => pair.Key != borrowedInitialSource && !referenced.Contains(pair.Key)).ToArray())
        {
            try { await pair.Value.DisposeAsync().ConfigureAwait(false); artifacts.Remove(pair.Key); }
            catch (Exception error)
            { logger.LogWarning("Editing artifact cleanup deferred after {ExceptionType}", error.GetType().Name); }
        }
    }

    /// <summary>Builds stable metadata identities after validating a bounded native source selection.</summary>
    private static ImmutableArray<EditingPage> CreatePages(IEditingArtifactLease source, IEnumerable<int> indices)
    {
        var selected = indices.Take(DocumentEditingState.MaximumPages + 1).ToArray();
        if (selected.Length is 0 or > DocumentEditingState.MaximumPages || selected.Distinct().Count() != selected.Length ||
            selected.Any(index => index < 0 || index >= source.NativePages.Length)) throw new ArgumentException("Invalid import page indices.");
        return selected.Select(index => new EditingPage(Guid.NewGuid(), source.Id, index, source.NativePages[index],
            new(0), source.NativePages[index].Bounds)).ToImmutableArray();
    }

    /// <summary>Validates all transferred source metadata before retaining a resource or accepting a graph.</summary>
    internal static void ValidateArtifact(IEditingArtifactLease source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Id == Guid.Empty || source.NativePages.IsDefaultOrEmpty || source.NativePages.Length > DocumentEditingState.MaximumPages ||
            !Enum.IsDefined(source.PreferredOutput) || source.Bytes <= 0 || source.Sha256 is null || source.Sha256.Length != 64 ||
            source.Sha256.Any(value => !char.IsAsciiHexDigit(value))) throw new InvalidDataException("Invalid editing artifact metadata.");
        foreach (var page in source.NativePages) page.Validate();
    }
    /// <summary>Rejects default/oversized arrays before the domain enumerates a selected-page batch.</summary>
    private static ImmutableArray<Guid> Selection(ImmutableArray<Guid> values) => !values.IsDefault && values.Length <= DocumentEditingState.MaximumPages
        ? values : throw new ArgumentException("Invalid editing page selection.");
    /// <summary>Materializes metadata only on the consumer, so graph/history cannot race a state reader.</summary>
    private DocumentEditingViewSnapshot Capture()
    {
        if (capturedGraph is null || capturedGraph.Revision != graph.Revision)
        { renditionCache.RemoveFullPages(renditionOwner); capturedGraph = graph.Snapshot(); }
        if (availability != DocumentEditingAvailability.Available || Volatile.Read(ref closing) != 0) renditionCache.RemoveOwner(renditionOwner);
        return new(capturedGraph, availability);
    }
    /// <summary>Explains a frozen baseline without exposing paths, signature contents or hidden identities.</summary>
    private string AvailabilityMessage() => availability switch
    {
        DocumentEditingAvailability.Denied => "Доступ к исходному изображению отозван. Черновик сохранён.",
        DocumentEditingAvailability.SignedReadOnly => "Подпись запрещает редактирование изображения. Черновик сохранён.",
        _ => "Исходный документ или изображение изменились. Черновик сохранён; требуется разрешить конфликт."
    };

    /// <summary>Stops admission and observes one shared complete shutdown task, including every owned artifact.</summary>
    public ValueTask DisposeAsync() { lock (shutdownSync) return new(shutdown ??= ShutdownAsync()); }
    /// <summary>Cancels dependencies outside queue admission, drains requests, then releases only session-owned leases.</summary>
    private async Task ShutdownAsync()
    {
        Interlocked.Exchange(ref closing, 1); queue.Writer.TryComplete(); var failures = new List<Exception>();
        try { await lifetime.CancelAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        try { await consumer.ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        preparedOutput = null;
        foreach (var output in preparedArtifacts.ToArray())
        {
            try { await output.DisposeAsync().ConfigureAwait(false); preparedArtifacts.Remove(output); }
            catch (Exception error) { failures.Add(error); try { logger.LogWarning("Editing output close cleanup failed with {ExceptionType}", error.GetType().Name); } catch { } }
        }
        foreach (var pair in artifacts.ToArray())
        {
            if (pair.Key == borrowedInitialSource) { artifacts.Remove(pair.Key); continue; }
            try { await pair.Value.DisposeAsync().ConfigureAwait(false); artifacts.Remove(pair.Key); }
            catch (Exception error) { failures.Add(error); logger.LogWarning("Editing close cleanup failed with {ExceptionType}", error.GetType().Name); }
        }
        lifetime.Dispose();
        if (failures.Count > 0) throw new AggregateException("Editing owner cleanup failed.", failures);
    }

    /// <summary>Owns one finite request cancellation scope and asynchronous completion until its consumer finishes.</summary>
    private sealed class Pending : IDisposable
    {
        private readonly DatabaseAwareDeadline limit;
        private readonly CancellationTokenSource linked;
        internal EditingRequest Request { get; }
        internal CancellationToken Caller { get; }
        internal Guid? PanelOwner { get; } = DatabaseActivity.CurrentPanelOwner;
        internal CancellationToken Token => linked.Token;
        internal TaskCompletionSource<EditingRequestResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Pending(EditingRequest request, CancellationToken caller, CancellationToken lifetime, TimeSpan timeout)
        { Request = request; Caller = caller; limit = new(timeout, activate: false); linked = CancellationTokenSource.CreateLinkedTokenSource(caller, lifetime, limit.Token); }
        internal IDisposable ActivateDeadline() => limit.Activate();
        public void Dispose() { linked.Dispose(); limit.Dispose(); }
    }
}
