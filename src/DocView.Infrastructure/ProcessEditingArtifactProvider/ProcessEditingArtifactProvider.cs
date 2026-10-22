using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Explicit local picker selection; disposal unregisters an unused token but never deletes the user's file.</summary>
/// <remarks>The file-picker adapter owns this registration while the Application imports through its opaque value.
/// A consumed token cannot be replayed; no filename crosses into Domain/Application or operational logs.</remarks>
public sealed class EditingImportChoice : IEditingImportRegistration
{
    private readonly ProcessEditingArtifactProvider owner;
    private int released;
    /// <summary>Opaque captured selection passed to InsertEditingPages.</summary>
    public EditingImportSelection Selection { get; }
    internal EditingImportChoice(ProcessEditingArtifactProvider owner, Guid id) { this.owner = owner; Selection = new(id); }
    /// <summary>Forgets only an unused picker path; imported private sources have their own asynchronous lease.</summary>
    public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) owner.RemoveSelection(Selection.Id); }
}

/// <summary>Owns immutable private working files and selected local imports through bounded isolated preparation workers.</summary>
/// <remarks>Composition owns this adapter and disposes it after all edit sessions. One active preparation,
/// eight waiting preparations, at most 64 retained/partial artifact identities and 4 GiB retained source bytes;
/// each source is at most 1 GiB.
/// Archive discovery uses the exact captured origin; only a missing copy falls through to another root.
/// All source copy/hash/native inspection and private deletion run in deadline/job-limited processes.
/// A local read-share guard seals each accepted private file until its lease releases it. The small synchronous
/// guard acquisition/release and large metadata mapping run on an owned pool task, never the caller's UI thread.
/// No timers except operation deadlines; failed cleanup stays registered for shutdown retry, never forgotten.
/// Local JPEG/PNG/BMP keep their original encoding; preferred TIF/PDF output does not imply conversion capability.</remarks>
public sealed partial class ProcessEditingArtifactProvider : IEditingArtifactProvider, IEditingArtifactRenderer, IEditingArtifactAnnotationReader, IEditingArtifactAnnotationGroupReader,
    IEditingArtifactOutputPreparer, IEditingArtifactCacheValidator, IStampBitmapDecoder, IStampPageCompositor, IAsyncDisposable
{
    /// <summary>Whole-adapter private-file budget, including retained redo/import artifacts.</summary>
    public const long MaximumRetainedBytes = 4L * 1024 * 1024 * 1024;
    /// <summary>Bounds owned file identities, including failed partial cleanup targets.</summary>
    public const int MaximumRetainedArtifacts = 64;
    private readonly IArchiveLocationProvider locations;
    private readonly StandDocumentSaveBoundary? standaloneSources;
    private readonly ILogger<ProcessEditingArtifactProvider> logger;
    private readonly EditingWorkerTransport worker;
    private readonly string workspace;
    private readonly int? sourceCodePage;
    // One active copy/inspection controls native memory and transient disk growth across all document owners.
    private readonly SemaphoreSlim preparationGate = new(1, 1);
    // Across all owners, one native display worker plus eight admitted waits bounds process/frame memory.
    private readonly SemaphoreSlim renderingGate = new(1, 1);
    private int admittedRenders;
    private readonly CancellationTokenSource lifetime = new();
    private readonly CancellationToken lifetimeToken;
    // Protects file ownership, retained-byte accounting and unused picker registrations; no IO runs under this lock.
    private readonly object resourcesSync = new();
    private readonly Dictionary<Guid, string> selections = [];
    private readonly Dictionary<Guid, ImmutableArray<(FileStream Source, string Format)>> heldSelections = [];
    private readonly Dictionary<Guid, PrivateArtifactCleanupRequest> targets = [];
    private readonly Dictionary<Guid, ArtifactLease> leases = [];
    private long retainedBytes;
    private int admittedPreparations;
    private int closing;
    // Every disposal caller awaits the same complete cleanup rather than just an admission flag.
    private readonly object shutdownSync = new();
    private Task? shutdown;

    /// <summary>Creates a lazy per-instance workspace; constructor performs no directory/source IO.</summary>
    /// <param name="workspaceRoot">Trusted local application-data root chosen by composition, never a user document directory.</param>
    /// <param name="executable">Composition's fixed Imaging.Worker executable.</param>
    /// <param name="locations">Borrowed exact-origin archive-copy discovery adapter.</param>
    /// <param name="logger">Shared safe structured operation logging.</param>
    /// <param name="sourceCodePage">Explicit captured TIFF source encoding profile; null keeps unknown text opaque rather than guessing.</param>
    /// <param name="standaloneSources">Optional explicit stand owner; operation-named content never falls through to native archive naming.</param>
    public ProcessEditingArtifactProvider(string workspaceRoot, string executable, IArchiveLocationProvider locations,
        ILogger<ProcessEditingArtifactProvider> logger, int? sourceCodePage = null, StandDocumentSaveBoundary? standaloneSources = null)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot) || !Path.IsPathFullyQualified(workspaceRoot) || workspaceRoot.Length > 1900)
            throw new ArgumentException("Invalid working-copy root.", nameof(workspaceRoot));
        if (sourceCodePage is <= 0) throw new ArgumentException("Invalid source encoding profile.", nameof(sourceCodePage));
        this.sourceCodePage = sourceCodePage;
        this.standaloneSources = standaloneSources;
        workspace = Path.Combine(Path.GetFullPath(workspaceRoot), Guid.NewGuid().ToString("N"));
        this.locations = locations; this.logger = logger; worker = new(executable, logger); lifetimeToken = lifetime.Token;
    }

    /// <summary>Registers an explicit file-picker result without reading the source or granting database permissions.</summary>
    /// <remarks>Caller owns/disposes the returned registration. Maximum sixteen outstanding selections; no expiry timer.</remarks>
    public EditingImportChoice RegisterImport(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.Length > 2048)
            throw new ArgumentException("Invalid selected file.", nameof(path));
        _ = Format(path);
        lock (resourcesSync)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (selections.Count + heldSelections.Count >= 16) throw new DocumentContentException("Закройте незавершённый выбор файла импорта.");
            var id = Guid.NewGuid(); selections.Add(id, Path.GetFullPath(path)); return new(this, id);
        }
    }
    internal void RemoveSelection(Guid id) { lock (resourcesSync) { selections.Remove(id); heldSelections.Remove(id); } }

    /// <summary>Registers a borrowed read-only Windows file handle for one native import without reopening a source pathname.</summary>
    /// <remarks>Caller owns the stream and keeps it open without concurrent reads/seeks through awaited preparation.
    /// Registration consumes the existing sixteen-selection budget and grants no archive or deletion authority.</remarks>
    public EditingImportChoice RegisterHeldImport(FileStream source, string format)
        => RegisterHeldImports([(source, format)]);

    /// <summary>Registers one ordered all-source import; inspection and native merging finish before any save dispatch.</summary>
    /// <remarks>Streams are borrowed without pathname reopening. One to sixteen distinct files share existing
    /// registration/preparation/artifact budgets. The caller holds every source through awaited preparation.</remarks>
    public EditingImportChoice RegisterHeldImports(ImmutableArray<(FileStream Source, string Format)> sources)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (sources.IsDefaultOrEmpty || sources.Length > 16 || sources.Any(value => value.Source is null ||
            !value.Source.CanRead || value.Source.CanWrite || !value.Source.CanSeek || !NativeSourceFormat.IsSupported(value.Format)) ||
            sources.Select(value => value.Source).Distinct(ReferenceEqualityComparer.Instance).Count() != sources.Length)
            throw new ArgumentException("Distinct supported read-only held files required.");
        lock (resourcesSync)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (selections.Count + heldSelections.Count >= 16) throw new DocumentContentException("Закройте незавершённый выбор файла импорта.");
            var id = Guid.NewGuid(); heldSelections.Add(id, sources); return new(this, id);
        }
    }

    /// <inheritdoc />
    public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token) => OpenArchiveSourceAsync(access, false, token);

    /// <summary>Copies an admitted output-preview source with actual inspected geometry despite stale DB byte/page counts.</summary>
    /// <remarks>Original origin/image identity remains unchanged. This grants no release authority; the output
    /// workflow separately rechecks strict current revision/rights before audit or publication.</remarks>
    public Task<IEditingArtifactLease> OpenOutputSourceAsync(DocumentEditingAccess access, CancellationToken token) => OpenArchiveSourceAsync(access, true, token);

    private Task<IEditingArtifactLease> OpenArchiveSourceAsync(DocumentEditingAccess access, bool compatibleMetadata, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(access);
        return RunPreparationAsync(async ct =>
        {
            var image = access.Image;
            if (access.Origin is SimulatorDocumentContext)
            {
                if (standaloneSources is null) throw new DocumentContentException("Источник стенда сохранения не подключён.");
                var captured = await standaloneSources.ResolveEditingSourceAsync(access, ct).ConfigureAwait(false);
                var prepared = await PrepareOneAsync(captured.Path, image.Format, image.Bytes, image.Pages, ct, captured.Artifact.Sha256).ConfigureAwait(false);
                bool transferred = false;
                try
                {
                    if (!await standaloneSources.RecheckEditingSourceAsync(access, captured, ct).ConfigureAwait(false))
                        throw new DocumentContentException("Источник стенда изменился во время подготовки.");
                    transferred = true; return prepared;
                }
                finally { if (!transferred) await prepared.DisposeAsync().ConfigureAwait(false); }
            }
            var copies = await locations.ReadAsync(access.Origin, image.DocumentId, image.ImageId, ct).ConfigureAwait(false);
            if (copies is null) throw new DocumentContentException("Доступ к исходному изображению отозван.");
            if (copies.Count > DocumentContentCatalog.MaximumCopies || copies.Any(copy => copy.ArchiveId <= 0 ||
                string.IsNullOrWhiteSpace(copy.Root) || !Path.IsPathFullyQualified(copy.Root)) ||
                copies.Select(copy => copy.ArchiveId).Distinct().Count() != copies.Count) throw new InvalidDataException("Invalid edit source copies.");
            foreach (var copy in copies.OrderByDescending(copy => copy.IsLocal).ThenBy(copy => copy.ArchiveId))
            {
                ct.ThrowIfCancellationRequested();
                using var copyScope = logger.BeginScope(new Dictionary<string, object> { ["ArchiveId"] = copy.ArchiveId });
                logger.LogInformation("Editing source selection: image {ImageId}, archive {ArchiveId}, expected bytes {Expected}, expected pages {Pages}, reason {Reason}",
                    image.ImageId, copy.ArchiveId, image.Bytes, image.Pages, "LocalThenArchiveId");
                try
                {
                    return await PrepareOneAsync(ArchiveImagePath.Resolve(copy.Root, image.ImageId, image.Format), image.Format,
                    compatibleMetadata ? null : image.Bytes, compatibleMetadata ? 0 : image.Pages, ct).ConfigureAwait(false);
                }
                catch (SourcePreparationFailureException error) when (error.Code == "MissingFile")
                { logger.LogDebug("Editing source copy absent for image {ImageId} in archive {ArchiveId}", image.ImageId, copy.ArchiveId); }
            }
            throw new DocumentContentException("Файл изображения отсутствует в доступных копиях архива.");
        }, token, access.Image.DocumentId, access.Image.ImageId);
    }

    /// <inheritdoc />
    public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView annotationView,
        int maxWidth, int maxHeight, CancellationToken token)
        => RenderAsync(source, page, annotations, annotationView, maxWidth, maxHeight, token, PageRenderPurpose.Page);
    /// <summary>Explicit base-only thumbnail admission; original/draft layers are neither inspected nor rendered.</summary>
    public Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int maxWidth, int maxHeight, CancellationToken token)
        => RenderAsync(source, page, null, new(), maxWidth, maxHeight, token, PageRenderPurpose.Thumbnail);
    private Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView annotationView,
        int maxWidth, int maxHeight, CancellationToken token, PageRenderPurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(page); page.Validate();
        ArgumentNullException.ThrowIfNull(annotationView); annotationView.Validate();
        if (annotations is not null && annotations.Page != page.Id) throw new ArgumentException("Annotation state belongs to another page.");
        ArtifactLease artifact; PrivateArtifactCleanupRequest target;
        lock (resourcesSync)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (source is not ArtifactLease candidate || !leases.TryGetValue(source.Id, out artifact!) || !ReferenceEquals(candidate, artifact) ||
                !targets.TryGetValue(source.Id, out target!) || page.ArtifactId != source.Id || !page.IsIncluded ||
                page.SourcePageIndex >= artifact.NativePages.Length || page.Geometry != artifact.NativePages[page.SourcePageIndex])
                throw new ArgumentException("Render source is not this adapter's owned native page.");
        }
        PageProtocol.Validate(new(PrivateArtifactCleanupProtocol.Resolve(target), page.SourcePageIndex, maxWidth, maxHeight));
        if (Interlocked.Increment(ref admittedRenders) > 9)
        {
            Interlocked.Decrement(ref admittedRenders);
            return Task.FromException<PageFrame>(new DocumentContentException("Очередь просмотра черновиков заполнена. Повторите загрузку страницы."));
        }
        return RenderCoreAsync(artifact, target, page, annotations, annotationView, maxWidth, maxHeight, token, purpose);
    }
    /// <summary>Owns one lease read registration and bounded native process through cancellation and actual exit.</summary>
    private async Task<PageFrame> RenderCoreAsync(ArtifactLease artifact, PrivateArtifactCleanupRequest target, EditingPage page,
        EditingPageAnnotations? annotations, EditingAnnotationView annotationView, int maxWidth, int maxHeight, CancellationToken token, PageRenderPurpose purpose)
    {
        bool reading = false, rendering = false;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, artifact.ReaderLifetime, limit.Token);
        try
        {
            // Lease gate comes first: a reader waiting on the global native budget is still cancellable/drainable by lease close.
            await artifact.EnterReaderAsync(linked.Token).ConfigureAwait(false); reading = true;
            await renderingGate.WaitAsync(linked.Token).ConfigureAwait(false); rendering = true;
            var crop = page.Crop;
            var request = new DocView.Imaging.Contracts.PageRequest(PrivateArtifactCleanupProtocol.Resolve(target), page.SourcePageIndex, maxWidth, maxHeight,
                page.Transform.QuarterTurns, artifact.Bytes, artifact.SourceFormat, artifact.NativePages.Length,
                new(crop.X, crop.Y, crop.Width, crop.Height, page.Transform.FlipX, page.Transform.FlipY), Color: NativeColor(page.Color),
                SourceCodePage: sourceCodePage, Purpose: purpose);
            var edits = annotations is { IsModified: true } ? annotations.Marks.Where(mark => !mark.IsRemoved && mark.CanEdit).Select(NativeEdit).ToImmutableArray() : [];
            var removed = annotations is { IsModified: true } ? annotations.Marks.Where(mark => mark.IsRemoved && mark.SourceOrdinal is not null)
                .Select(mark => mark.SourceOrdinal!.Value).ToImmutableArray() : [];
            var plan = new AnnotationRenderPlan(request, annotations?.IsModified == true, edits, removed, annotationView.Mode.ToString(),
                annotationView.Mode == EditingAnnotationViewMode.CurrentGroup ? annotationView.CurrentGroup : null,
                annotationView.Mode == EditingAnnotationViewMode.SelectedGroups ? annotationView.Groups?.Order(StringComparer.Ordinal).ToImmutableArray() ?? [] : []);
            return purpose == PageRenderPurpose.Thumbnail
                ? await worker.RenderAsync(request, linked.Token).ConfigureAwait(false)
                : await worker.RenderAnnotationsAsync(plan, linked.Token).ConfigureAwait(false);
        }
        catch (EditingPageRenderFailureException error)
        {
            if (purpose == PageRenderPurpose.Thumbnail)
                throw new ThumbnailRenderException(error.Code, null, "Не удалось прочитать базовую страницу рабочей копии.");
            throw new DocumentContentException(error.Code switch
            {
                "UnsupportedContent" => "Просмотр этих слоёв или преобразование цвета этой страницы ещё не поддерживаются. Исходные данные сохранены.",
                "Unsupported" => "Страница или область обрезки превышает поддерживаемый бюджет декодера.",
                "IntegrityViolation" => "Рабочая копия не соответствует проверенным данным изображения.",
                _ => "Не удалось прочитать страницу рабочей копии. Черновик сохранён."
            });
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !token.IsCancellationRequested &&
            !lifetimeToken.IsCancellationRequested && !artifact.ReaderLifetime.IsCancellationRequested)
        { throw new TimeoutException("Editing preview deadline exceeded."); }
        finally
        {
            if (rendering) renderingGate.Release(); if (reading) artifact.ExitReader(); Interlocked.Decrement(ref admittedRenders);
        }
    }

    /// <inheritdoc />
    public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return RunPreparationAsync(async ct =>
        {
            string? path = null; ImmutableArray<(FileStream Source, string Format)> held = default;
            lock (resourcesSync)
            {
                if (heldSelections.Remove(selection.Id, out var capturedHold)) held = capturedHold;
                else if (selections.Remove(selection.Id, out var captured)) path = captured;
                else throw new DocumentContentException("Выбор файла импорта больше недоступен.");
            }
            return !held.IsDefault
                ? await PrepareHeldImportsAsync(held, ct).ConfigureAwait(false)
                : await PrepareOneAsync(path!, Format(path!), null, 0, ct).ConfigureAwait(false);
        }, token);
    }

    /// <summary>Runs one owned preparation away from UI, with finite admission/dependency lifetime and sanitized failure.</summary>
    private Task<IEditingArtifactLease> RunPreparationAsync(Func<CancellationToken, Task<IEditingArtifactLease>> prepare,
        CancellationToken token, int? documentId = null, int? imageId = null, bool nativeOutput = false)
    {
        if (Interlocked.Increment(ref admittedPreparations) > DocumentEditingSession.QueueCapacity + 1)
        {
            Interlocked.Decrement(ref admittedPreparations);
            return Task.FromException<IEditingArtifactLease>(new DocumentContentException("Очередь подготовки рабочих копий заполнена. Повторите действие после завершения текущего."));
        }
        return Task.Run(async () =>
        {
            using var limit = new DatabaseAwareDeadline(TimeSpan.FromMinutes(nativeOutput ? 5 : 2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, limit.Token);
            var watch = Stopwatch.StartNew(); string outcome = "Failed"; bool acquired = false;
            using var scope = logger.BeginScope(new Dictionary<string, object?>
            {
                ["RequestId"] = Guid.NewGuid(),
                ["Operation"] = nativeOutput ? "Editing.PrepareNativeOutput" : "Editing.PrepareArtifact",
                ["DocumentId"] = documentId,
                ["ImageId"] = imageId
            });
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                await preparationGate.WaitAsync(linked.Token).ConfigureAwait(false); acquired = true;
                ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
                await DrainPartialTargetsAsync(linked.Token).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested();
                var result = await prepare(linked.Token).ConfigureAwait(false); outcome = "Prepared"; return result;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || lifetimeToken.IsCancellationRequested)
            { outcome = "Cancelled"; throw; }
            catch (OperationCanceledException) when (limit.IsCancellationRequested)
            { outcome = "TimedOut"; throw new DocumentContentException("Подготовка рабочей копии превысила время ожидания."); }
            catch (SourcePreparationFailureException error)
            {
                try
                {
                    logger.Log(error.Code == "PreparationFailed" ? LogLevel.Error : LogLevel.Warning, new EventId(2426, "EditingSourceFileFailure"), error,
                    "Editing source preparation ended with {IssueCode}; output capability {OutputRefusal}", error.Code, error.OutputRefusal);
                }
                catch { }
                outcome = error.Code; throw new DocumentContentException(error.Code switch
                {
                    "IntegrityViolation" => "Файл изображения не соответствует исходным данным. Обновите документ и проверьте архивную копию.",
                    "Unsupported" when error.OutputRefusal == NativeOutputRefusal.TiffMetadata => "TIFF содержит метаданные или цветовой профиль, для которых пока нет преобразования в PDF без потери данных. Исходник и черновик сохранены.",
                    "Unsupported" when error.OutputRefusal == NativeOutputRefusal.PhysicalGeometry => "Разрешение страницы (DPI) или сочетание её геометрии и слоёв пока не поддерживается для этого преобразования в PDF. Исходник и черновик сохранены.",
                    "Unsupported" when error.OutputRefusal is NativeOutputRefusal.RasterPageBudget or NativeOutputRefusal.RasterDocumentBudget or NativeOutputRefusal.RetainedLayers => "Объём растровых данных для этого сочетания форматов и слоёв превышает возможности преобразования. Исходник и черновик сохранены.",
                    "Unsupported" when error.OutputRefusal == NativeOutputRefusal.TiffSamples => "Кодирование или глубина цвета этой TIFF-страницы пока не поддерживаются для преобразования в PDF без потери данных. Исходник и черновик сохранены.",
                    "Unsupported" when error.OutputRefusal == NativeOutputRefusal.OutputCapacity => "Результат преобразования превышает допустимый объём рабочего файла. Исходник и черновик сохранены.",
                    "Unsupported" => nativeOutput ? "Выбранное преобразование или дополнительные объекты пока не поддерживаются при подготовке файла. Черновик сохранён."
                        : "Этот формат или размер документа пока не поддерживается редактором.",
                    "AccessDenied" => "Нет доступа к исходному файлу изображения.",
                    _ => "Не удалось подготовить исходный файл изображения."
                });
            }
            catch (DocumentContentException) { outcome = "Unavailable"; throw; }
            catch (Exception error)
            {
                try { logger.LogError(new EventId(2426, "EditingSourceFileFailure"), error, "Editing artifact preparation failed with {ExceptionType}", error.GetType().Name); } catch { }
                throw new DocumentContentException("Не удалось подготовить рабочую копию изображения.");
            }
            finally
            {
                if (acquired) preparationGate.Release();
                Interlocked.Decrement(ref admittedPreparations);
                logger.LogInformation("Editing artifact preparation ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds);
            }
        });
    }

    /// <summary>Confirms prior non-lease partial cleanup before admitting another file outside retained-byte accounting.</summary>
    /// <remarks>The preparation consumer holds preparationGate, so at most one bounded partial can exist in
    /// addition to retained leases. Each cleanup has its own five-second worker/job deadline; request cancellation
    /// waits for that observed cleanup then prevents new dispatch. Failure keeps the target registered and denies
    /// another preparation instead of accumulating up to 64 unaccounted source-sized files. Shutdown retries only
    /// these owned identities; this never deletes source files or traverses directory trees.</remarks>
    private async Task DrainPartialTargetsAsync(CancellationToken token)
    {
        PrivateArtifactCleanupRequest[] partial;
        lock (resourcesSync) partial = targets.Values.Where(target => !leases.ContainsKey(target.ArtifactId)).ToArray();
        foreach (var target in partial)
        {
            token.ThrowIfCancellationRequested();
            try { await CleanupTargetAsync(target).ConfigureAwait(false); }
            catch (Exception error)
            {
                token.ThrowIfCancellationRequested();
                try { logger.LogWarning("Editing partial cleanup blocked preparation after {ExceptionType}", error.GetType().Name); } catch { }
                throw new DocumentContentException("Не удалось удалить незавершённый рабочий файл. Подготовка нового файла пока недоступна.");
            }
            token.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Registers private ownership before dispatch; retains a file only after a complete verified worker receipt.</summary>
    private async Task<IEditingArtifactLease> PrepareOneAsync(string path, string format, long? expectedBytes, int expectedPages, CancellationToken token, string? expectedSha256 = null, FileStream? heldSource = null)
    {
        var id = Guid.NewGuid(); var target = new PrivateArtifactCleanupRequest(workspace, id, format);
        string preparedPath = PrivateArtifactCleanupProtocol.Resolve(target); bool transferred = false; FileStream? guard = null;
        lock (resourcesSync)
        {
            if (targets.Count >= MaximumRetainedArtifacts) throw new DocumentContentException("Достигнут предел рабочих файлов редактора.");
            targets.Add(id, target);
        }
        try
        {
            var result = heldSource is null
                ? await worker.PrepareAsync(new(path, preparedPath, expectedBytes, format, expectedPages), token).ConfigureAwait(false)
                : await worker.PrepareHeldAsync(heldSource, preparedPath, format, expectedBytes!.Value, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (result.Format != format || expectedBytes is { } bytes && result.Bytes != bytes || expectedPages > 0 && result.Pages.Length != expectedPages)
                throw new InvalidDataException("Inconsistent working-copy receipt.");
            if (expectedSha256 is not null && !string.Equals(expectedSha256, result.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Working-copy fingerprint differs from standalone canonical content.");
            guard = File.Open(preparedPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (guard.Length != result.Bytes) throw new InvalidDataException("Private copy length changed after inspection.");
            var pages = result.Pages.Select(page => new EditingPageGeometry(page.Width, page.Height, page.DpiX, page.DpiY,
                page.Pdf is null ? EditingCoordinateSpace.Pixels : EditingCoordinateSpace.PdfPoints)).ToImmutableArray();
            foreach (var page in pages) page.Validate();
            lock (resourcesSync)
            {
                token.ThrowIfCancellationRequested();
                if (Volatile.Read(ref closing) != 0) throw new OperationCanceledException(lifetimeToken);
                if (retainedBytes + result.Bytes > MaximumRetainedBytes) throw new DocumentContentException("Достигнут предел объёма рабочих копий редактора.");
                var lease = new ArtifactLease(this, id, guard, result, pages); leases.Add(id, lease); retainedBytes += result.Bytes;
                guard = null; transferred = true; return lease;
            }
        }
        finally
        {
            guard?.Dispose();
            if (!transferred)
            {
                try { await CleanupTargetAsync(target).ConfigureAwait(false); }
                catch (Exception error) { logger.LogWarning("Partial editing artifact retained for cleanup after {ExceptionType}", error.GetType().Name); }
            }
        }
    }

    /// <summary>Confirms worker deletion before retiring ownership; a failed partial remains registered for shutdown retry.</summary>
    private async Task CleanupTargetAsync(PrivateArtifactCleanupRequest target)
    {
        await worker.CleanupAsync(target).ConfigureAwait(false);
        lock (resourcesSync) targets.Remove(target.ArtifactId);
    }
    /// <summary>Releases one immutable guard and its owned file; failed cleanup remains visible to provider shutdown.</summary>
    private async Task ReleaseAsync(ArtifactLease lease)
    {
        PrivateArtifactCleanupRequest? target;
        lock (resourcesSync)
        {
            if (!leases.TryGetValue(lease.Id, out var current) || !ReferenceEquals(current, lease)) return;
            target = targets.GetValueOrDefault(lease.Id);
        }
        await lease.StopReadersAsync().ConfigureAwait(false);
        try
        {
            lease.ReleaseGuard();
            if (target is null) throw new InvalidDataException("Lost editing file ownership.");
            await CleanupTargetAsync(target).ConfigureAwait(false);
            lock (resourcesSync) { if (leases.Remove(lease.Id)) retainedBytes -= lease.Bytes; }
            lease.CompleteRelease();
        }
        finally { lease.ExitReader(); }
    }
    /// <summary>Local input admission, independent of the archive's restricted TIF/PDF storage formats.</summary>
    private static string Format(string path) => NativeSourceFormat.FromPath(path) ??
        throw new DocumentContentException("Импорт этого формата ещё не подключён. Доступны TIF/PDF/JPEG/PNG/BMP.");

    /// <summary>Cancels preparation and observes one shared shutdown, retrying any owned failed cleanup target.</summary>
    public ValueTask DisposeAsync()
    {
        lock (shutdownSync)
        {
            if (shutdown is null || shutdown.IsCompleted && !shutdown.IsCompletedSuccessfully) shutdown = Task.Run(ShutdownAsync);
            return new(shutdown);
        }
    }
    /// <summary>Stops admission, drains the active preparation, releases guards and cleans only registered private artifacts.</summary>
    private async Task ShutdownAsync()
    {
        Interlocked.Exchange(ref closing, 1); var failures = new List<Exception>();
        try { await lifetime.CancelAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        await preparationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            // Stamp decodes have no artifact reader; still observe their process exit before disposing provider lifetime.
            await renderingGate.WaitAsync().ConfigureAwait(false); renderingGate.Release();
            await worker.DisposeRenderSessionAsync().ConfigureAwait(false);
            ArtifactLease[] owned; lock (resourcesSync) { selections.Clear(); heldSelections.Clear(); owned = leases.Values.ToArray(); }
            foreach (var lease in owned)
            {
                try { await lease.DisposeAsync().ConfigureAwait(false); }
                catch
                {
                    // Await the first owned release before one shutdown retry; never race two deletions of this artifact.
                    try { await lease.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception error) { failures.Add(error); logger.LogWarning("Editing artifact close failed with {ExceptionType}", error.GetType().Name); }
                }
            }
            PrivateArtifactCleanupRequest[] partial; lock (resourcesSync) partial = targets.Values.Where(target => !leases.ContainsKey(target.ArtifactId)).ToArray();
            foreach (var target in partial)
            {
                try { await CleanupTargetAsync(target).ConfigureAwait(false); }
                catch (Exception error) { failures.Add(error); logger.LogWarning("Editing partial close failed with {ExceptionType}", error.GetType().Name); }
            }
        }
        finally { preparationGate.Release(); }
        if (failures.Count > 0) throw new AggregateException("Editing artifact cleanup was incomplete.", failures);
        lifetime.Dispose();
    }

    /// <summary>Owns one local read-share guard and borrows provider cleanup; no native handle or path enters the public lease.</summary>
    private sealed class ArtifactLease : IEditingArtifactLease
    {
        private readonly ProcessEditingArtifactProvider owner;
        private readonly FileStream guard;
        private readonly PreparedEditingSource nativeSource;
        private readonly CancellationTokenSource readers = new();
        private readonly CancellationToken readerLifetime;
        // A borrowed render holds this gate through process exit; deletion acquires it only after canceling all readers.
        private readonly SemaphoreSlim readerGate = new(1, 1);
        private bool releasing;
        // Concurrent release awaits the same cleanup; a completed failed attempt permits explicit owned cleanup retry.
        private readonly object releaseSync = new();
        private Task? release;
        public Guid Id { get; }
        public ImmutableArray<EditingPageGeometry> NativePages { get; }
        public EditingOutputFormat PreferredOutput => nativeSource.Format == "PDF" ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff;
        /// <summary>Actual immutable encoding; render/inspection must never infer it from the preferred save format.</summary>
        internal string SourceFormat => nativeSource.Format;
        public long Bytes => nativeSource.Bytes;
        public string Sha256 => nativeSource.Sha256;
        /// <summary>Borrowed original inspection facts for private selected-page protocols; they contain no native handles.</summary>
        internal NativeEditingPage NativePage(int index) => nativeSource.Pages[index];
        internal ArtifactLease(ProcessEditingArtifactProvider owner, Guid id, FileStream guard, PreparedEditingSource nativeSource,
            ImmutableArray<EditingPageGeometry> pages)
        { this.owner = owner; Id = id; this.guard = guard; this.nativeSource = nativeSource; NativePages = pages; readerLifetime = readers.Token; }
        internal CancellationToken ReaderLifetime => readerLifetime;
        /// <summary>Only read under the lease reader gate; the Windows read-share seal has remained open since validated preparation.</summary>
        internal bool HasReadGuard => guard.CanRead && !guard.SafeFileHandle.IsClosed;
        internal async Task EnterReaderAsync(CancellationToken token)
        {
            lock (releaseSync) { ObjectDisposedException.ThrowIf(releasing, this); }
            await readerGate.WaitAsync(token).ConfigureAwait(false);
            lock (releaseSync)
            {
                if (!releasing) return;
                readerGate.Release(); throw new ObjectDisposedException(nameof(ArtifactLease));
            }
        }
        /// <summary>Stops new readers, cancels queued/active native rendering and reserves the gate for observed file cleanup.</summary>
        internal async Task StopReadersAsync()
        {
            lock (releaseSync) releasing = true;
            try { await readers.CancelAsync().ConfigureAwait(false); }
            catch (Exception error) { try { owner.logger.LogWarning("Editing reader cancellation failed with {ExceptionType}", error.GetType().Name); } catch { } }
            await readerGate.WaitAsync().ConfigureAwait(false);
        }
        internal void ExitReader() => readerGate.Release();
        internal void CompleteRelease() => readers.Dispose();
        internal void ReleaseGuard() => guard.Dispose();
        public ValueTask DisposeAsync()
        {
            lock (releaseSync)
            {
                releasing = true;
                if (release is null || release.IsCompleted && !release.IsCompletedSuccessfully) release = Task.Run(() => owner.ReleaseAsync(this));
                return new(release);
            }
        }
    }
}
