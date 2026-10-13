using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Reads metadata and exact image revisions after rechecking the captured document-origin authority.</summary>
public interface IDocumentContentReader
{
    /// <summary>Returns an authorized bounded catalog, including an empty catalog; null means unavailable origin/document.</summary>
    Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Returns current metadata and rotation for this exact image, or null after revocation/removal.</summary>
    /// <remarks>Does not silently substitute the main image. PageIndex is zero-based; stored rotation is clockwise quarter turns.</remarks>
    Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int pageIndex, CancellationToken token);
}

/// <summary>Exact current image facts and one page's stored view rotation; owns no stream or native resource.</summary>
public sealed record DocumentImagePage(DocumentImageMetadata Image, int StoredQuarterTurns);

/// <summary>DB-neutral readable copy metadata; a configured adapter decides locality, never the application UI.</summary>
/// <remarks>Root is provider configuration, not a user-supplied filename. Only the file/renderer adapter resolves image naming.</remarks>
public sealed record ArchiveImageLocation(int ArchiveId, string Name, string Root, bool IsLocal);

/// <summary>Read-only archive discovery, deliberately separate from replication side effects.</summary>
public interface IArchiveLocationProvider
{
    /// <summary>Returns copies of the exact authorized image; null denotes lost authority, empty means no registered copy.</summary>
    Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token);
}

/// <summary>Explicit outcomes of a copy command; queued does not assert that the physical file already exists.</summary>
public enum ArchiveCopyOutcome
{
    /// <summary>Destination already contains registered content; a subsequent guarded read must still validate it.</summary>
    Available,
    /// <summary>A production or simulation queue accepted the request; completion arrives separately.</summary>
    Queued,
    /// <summary>Replication is disabled or its required external capability is unavailable.</summary>
    Unsupported,
    /// <summary>Origin, image or destination is no longer authorized.</summary>
    Denied
}

/// <summary>Replication command port; implemented separately from copy enumeration and replaced explicitly on the stand.</summary>
public interface IArchiveCopyRequester
{
    /// <summary>Reauthorizes the exact source/destination and requests a copy without synchronous polling.</summary>
    /// <remarks>Caller owns the task. An uncertain response must not cause automatic resubmission.
    /// Queued completion is observed through notifications and a fresh authorized location read.</remarks>
    Task<ArchiveCopyOutcome> RequestAsync(DocumentReadContext context, int documentId, int imageId, int destinationArchiveId, CancellationToken token);
}

/// <summary>Sanitized content failure consumed by portable presentation; paths/provider details never appear in its message.</summary>
public sealed class DocumentContentException(string message) : Exception(message);

/// <summary>Coordinates complete variant metadata and exact-image rendering without WPF, filesystem or SQL dependencies.</summary>
/// <remarks>Called by content/viewport ViewModels on any context. Each caller owns its task, with propagated cancellation
/// and a 30-second deadline. Full-page reader/location ports recheck authority per call; thumbnails borrow an image-load snapshot.
/// No implicit replication or write retry.
/// Renderer lifetime belongs to its composition/session owner. A returned BGRA frame transfers ownership to the caller.</remarks>
public sealed partial class DocumentContentCatalog(IDocumentContentReader reader, IArchiveLocationProvider locations,
    IImagePageRenderer renderer, ILogger<DocumentContentCatalog> logger, DocumentFullPageCache? fullPages = null,
    IDocumentPageOverlayComposer? overlays = null, IManagementDiagnostics? management = null)
{
    /// <summary>Borrowed common diagnostic sink for this catalog's window-local thumbnail admission; no second logger is created.</summary>
    public ILogger ThumbnailDiagnostics => logger;
    /// <summary>Upper catalog bound, checked without silently truncating old versions.</summary>
    public const int MaximumVariants = 1024;
    /// <summary>Maximum copy roots passed to the bounded decoder.</summary>
    public const int MaximumCopies = 16;

    /// <summary>Rechecks exact revision and page rotation before borrowing cached pixels; a cache hit never replaces authorization.</summary>
    /// <remarks>Viewport consumers call this on visible pages only. Caller owns the finite task;
    /// no paths, bytes or live resources are returned.</remarks>
    public Task<DocumentImagePage> RevalidatePageAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex, CancellationToken token)
    {
        ValidateImage(expected, expected.DocumentId); if (pageIndex < 0) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        return Run("Content.CachedPage", async ct =>
        {
            var current = await reader.ReadPageAsync(context, expected.DocumentId, expected.ImageId, pageIndex, ct).ConfigureAwait(false);
            if (current is null) throw new DocumentContentException("Доступ к изображению отозван.");
            ValidateImage(current.Image, expected.DocumentId);
            if (current.Image != expected) throw new DocumentContentException("Изображение изменилось. Обновите список вариантов.");
            if (current.StoredQuarterTurns is < 0 or > 3) throw new InvalidDataException("Invalid stored rotation.");
            if (expected.Pages > 0 && pageIndex >= expected.Pages) throw new DocumentContentException("Страница отсутствует в выбранном изображении.");
            return current;
        }, token);
    }

    /// <summary>Loads immutable metadata without file bytes, rotations for every page or eager thumbnails.</summary>
    public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        => Run("Content.Catalog", async ct =>
        {
            var result = await reader.ReadAsync(context, Positive(documentId), ct).ConfigureAwait(false);
            if (result is not null) { Validate(result, documentId); result = result with { Images = result.Images.ToArray() }; }
            return result;
        }, token);

    /// <summary>Revalidates a selected image revision and stored page rotation, then renders only the requested page.</summary>
    /// <remarks>Missing/corrupt copy handling belongs to the decoder adapter. A stale revision fails before decoding;
    /// this method never replaces a selected old version with the current main image.
    /// Optional full-page cache requires fresh DB authority/rotation and technical source evidence;
    /// another DB check follows reuse. Disabled or unknown evidence always decodes. Thumbnail caching is separate.</remarks>
    public Task<PageFrame> RenderAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, CancellationToken token, DocumentRenderPurpose purpose = DocumentRenderPurpose.Page)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, purpose, compose: true);
    /// <summary>Reuses the immediate initial thumbnail source review once for page zero under the exact same cancellable request.</summary>
    /// <remarks>Catalog/context/revision/token mismatch or reuse falls back to fresh reads. Final page/access/rotation
    /// and volatile overlay checks remain mandatory; no session authorization or full-page cache is added.</remarks>
    public Task<PageFrame> RenderPreparedInitialPageAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, ThumbnailImageLoad prepared, CancellationToken token)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, DocumentRenderPurpose.Page, true, prepared: prepared);

    /// <summary>Applies volatile DB layers to an authorized immutable cached base before visible publication.</summary>
    /// <remarks>Only the thumbnail owner uses this split path; ordinary views call RenderAsync. Returned composite
    /// pixels must not enter a source-only cache. Explicit no-overlay simulations borrow the base unchanged;
    /// those callers still own the separate base authority checks.</remarks>
    public Task<PageFrame> ComposePageAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame source, CancellationToken token)
        => overlays is null ? Task.FromResult(source) : Run("Content.VisibleOverlays",
            ct => overlays.ComposeAsync(context, expected, pageIndex, viewQuarterTurns, expectedStoredQuarterTurns, source, ct), token);

    /// <summary>Returns only the authorized file rendition for bounded base caches/prefetch; it is not the complete visible page.</summary>
    /// <remarks>Thumbnail purpose is base-only and never composes overlays. Full-page RenderAsync performs that
    /// step itself; cached file pixels remain independent of DB stamp changes. No source or DB write occurs.</remarks>
    public Task<PageFrame> RenderSourceAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, CancellationToken token, DocumentRenderPurpose purpose = DocumentRenderPurpose.Page)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, purpose, compose: false);

    /// <summary>Fresh-authorized source ROI; excluded from the full-page cache regardless of its switch.</summary>
    public Task<PageFrame> RenderRegionAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, PageRenderRegion region, CancellationToken token)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, DocumentRenderPurpose.Page, true, region);

    /// <summary>Keeps file caching before volatile overlays, while carrying the exact rendered rotation through one deadline.</summary>
    private Task<PageFrame> RenderCoreAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, CancellationToken token, DocumentRenderPurpose purpose, bool compose, PageRenderRegion? region = null,
        ThumbnailImageLoad? prepared = null)
    {
        ValidateImage(expected, expected.DocumentId);
        if (pageIndex < 0 || viewQuarterTurns is < 0 or > 3 || width is < 1 or > PageProtocol.MaxDimension || height is < 1 or > PageProtocol.MaxDimension || !Enum.IsDefined(purpose))
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        return Run(compose ? "Content.Page" : "Content.SourcePage", async ct =>
        {
            long generation = fullPages?.Generation ?? 0;
            bool reuseInitial = prepared?.ConsumeInitialPage(this, context, expected, pageIndex, token) == true;
            var current = reuseInitial ? new DocumentImagePage(expected, prepared!.Source.StoredQuarterTurns) :
                await reader.ReadPageAsync(context, expected.DocumentId, expected.ImageId, pageIndex, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (current is null) throw new DocumentContentException("Изображение больше недоступно в выбранном контексте.");
            ValidateImage(current.Image, expected.DocumentId);
            if (current.Image != expected) throw new DocumentContentException("Изображение изменилось. Обновите список вариантов.");
            if (current.StoredQuarterTurns is < 0 or > 3) throw new InvalidDataException("Invalid stored rotation.");
            if (expected.Pages > 0 && pageIndex >= expected.Pages) throw new DocumentContentException("Страница отсутствует в выбранном изображении.");
            IReadOnlyList<ArchiveImageLocation>? copies = reuseInitial ? null :
                await locations.ReadAsync(context, expected.DocumentId, expected.ImageId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!reuseInitial && copies is null) throw new DocumentContentException("Доступ к изображению отозван.");
            if (!reuseInitial && (copies!.Count > MaximumCopies || copies.Any(x => x.ArchiveId <= 0 || string.IsNullOrWhiteSpace(x.Root))
                || copies.Select(x => x.ArchiveId).Distinct().Count() != copies.Count)) throw new InvalidDataException("Invalid image copies.");
            if (!reuseInitial && copies!.Count == 0) throw new DocumentContentException("В доступных архивах нет зарегистрированной копии изображения.");
            var image = reuseInitial ? prepared!.Source : new DocumentImage(expected.ImageId, expected.DocumentId, expected.Format, expected.Pages,
                copies!.OrderByDescending(x => x.IsLocal).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ArchiveId)
                    .Select(x => x.Root).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), current.StoredQuarterTurns,
                expected.Bytes > 0 ? expected.Bytes : null)
            { ReadOrigin = context };
            logger.LogDebug("Initial page source review {SourceReviewReuse}; page {PageIndex}", reuseInitial ? "SameRequestOnce" : "Fresh", pageIndex);
            int effectiveRotation = (viewQuarterTurns + current.StoredQuarterTurns) % 4;
            var cacheKey = new DocumentRenditionKey(context, expected, pageIndex, width, height, effectiveRotation);
            bool eligible = region is null && purpose == DocumentRenderPurpose.Page && fullPages?.Enabled == true && renderer is IImagePageCacheValidator;
            bool hit = false; PageFrame? frame = null;
            if (eligible && fullPages!.TryGet(cacheKey, generation, out var cached))
            {
                hit = await ((IImagePageCacheValidator)renderer).IsSourceCurrentAsync(image, cached!, ct).ConfigureAwait(false);
                if (hit) frame = cached; else fullPages.Remove(cacheKey);
            }
            frame ??= purpose == DocumentRenderPurpose.Thumbnail
                ? renderer is IThumbnailImagePageRenderer thumbnailRenderer
                    ? await thumbnailRenderer.RenderThumbnailAsync(image, pageIndex, width, height, effectiveRotation, ct).ConfigureAwait(false)
                    : throw new DocumentContentException("Адаптер не поддерживает базовые миниатюры.")
                : region is null ? await renderer.RenderAsync(image, pageIndex, width, height, effectiveRotation, ct).ConfigureAwait(false)
                : renderer is IImageRegionRenderer regional ? await regional.RenderRegionAsync(image, pageIndex, width, height, effectiveRotation, region, ct).ConfigureAwait(false)
                : throw new DocumentContentException("Просмотр исходных деталей недоступен для этого адаптера.");
            ct.ThrowIfCancellationRequested();
            bool overlayOwnsFinalSourceCheck = compose && purpose == DocumentRenderPurpose.Page && overlays is IValidatedSourcePageOverlayComposer;
            if (!overlayOwnsFinalSourceCheck)
            {
                var confirmed = await reader.ReadPageAsync(context, expected.DocumentId, expected.ImageId, pageIndex, ct).ConfigureAwait(false);
                if (confirmed is null) throw new DocumentContentException("Доступ к изображению отозван во время загрузки.");
                if (confirmed.Image != expected || confirmed.StoredQuarterTurns != current.StoredQuarterTurns)
                    throw new DocumentContentException("Изображение или поворот страницы изменились во время загрузки. Обновите документ.");
            }
            if (frame.PageCount <= pageIndex || frame.Width < 1 || frame.Height < 1 || frame.Width > width || frame.Height > height
                || (long)frame.Width * frame.Height > PageProtocol.MaxPixels || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
                throw new InvalidDataException("Invalid content frame.");
            if (purpose == DocumentRenderPurpose.Thumbnail && frame.Purpose != PageRenderPurpose.Thumbnail)
                throw new InvalidDataException("Layered frame cannot enter a base-only thumbnail path.");
            if (frame.SourceGeometry is { } geometry)
            {
                geometry.Validate();
                if (geometry.PageIndex != pageIndex || geometry.QuarterTurns != effectiveRotation ||
                    geometry.Space != (expected.Format == "PDF" ? "PdfPoints" : "Pixels"))
                    throw new InvalidDataException("Invalid content source geometry.");
            }
            ct.ThrowIfCancellationRequested();
            PageFrame result = frame;
            if (overlayOwnsFinalSourceCheck)
                result = await ((IValidatedSourcePageOverlayComposer)overlays!).ComposeValidatedSourceAsync(context, current, pageIndex, viewQuarterTurns, frame, ct).ConfigureAwait(false);
            else if (compose && purpose == DocumentRenderPurpose.Page && overlays is not null)
                result = await overlays.ComposeAsync(context, expected, pageIndex, viewQuarterTurns, current.StoredQuarterTurns, frame, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (eligible && !hit) fullPages!.Put(cacheKey, frame, generation);
            logger.LogDebug("Content full-page cache outcome {CacheOutcome}; page {PageIndex}", eligible ? hit ? "Hit" : "Miss" : "DisabledOrUnsupported", pageIndex);
            return result;
        }, token);
    }

    /// <summary>Rejects corrupt cross-document identities and overlarge catalogs while retaining missing-main diagnostics.</summary>
    public static void Validate(DocumentContentSnapshot snapshot, int documentId)
    {
        if (snapshot.DocumentId != Positive(documentId) || snapshot.MainImageId is <= 0 || snapshot.Images.Count > MaximumVariants
            || snapshot.Images.Select(x => x.ImageId).Distinct().Count() != snapshot.Images.Count) throw new InvalidDataException("Invalid content catalog.");
        foreach (var image in snapshot.Images) ValidateImage(image, documentId);
    }

    /// <summary>Enforces metadata bounds independently of concrete provider or presentation.</summary>
    internal static void ValidateImage(DocumentImageMetadata image, int documentId)
    {
        if (image.DocumentId != Positive(documentId) || image.ImageId <= 0 || image.SavedBy <= 0 || image.ModifiedBy <= 0
            || image.OriginalStorageId < 0 || image.StorageModifiedBy <= 0 || image.Pages < 0 || image.Bytes < 0 || image.PrintedFormId is <= 0
            || image.Format is not ("TIF" or "PDF")) throw new InvalidDataException("Invalid image metadata.");
    }
    private static int Positive(int id) => id > 0 ? id : throw new ArgumentOutOfRangeException(nameof(id));
    /// <summary>Owns finite dependency cancellation and safe operation timing; callbacks never require a UI Dispatcher.</summary>
    private async Task<T> Run<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); using var deadline = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var measured = new ManagementOperationSpan(management, operation, "ContentPipeline");
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = ManagementOperationSpan.CurrentId!.Value, ["Operation"] = operation });
        var elapsed = Stopwatch.StartNew(); var outcome = "Failed"; logger.LogInformation("Content operation started");
        try { var result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested(); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new DocumentContentException("Время ожидания содержимого истекло."); }
        catch (Exception error) { logger.LogError(error, "Content operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { measured.End(outcome == "Completed" ? OperationOutcome.Success : outcome == "Cancelled" ? OperationOutcome.Cancelled : outcome == "TimedOut" ? OperationOutcome.Timeout : OperationOutcome.Error); logger.LogInformation("Content operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, elapsed.ElapsedMilliseconds); }
    }
}
