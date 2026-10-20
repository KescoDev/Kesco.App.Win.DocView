using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Main-image metadata and read locations captured during image-load admission.</summary>
/// <remarks>Archive roots are adapter configuration, not user input. No stream or native handle crosses this boundary.
/// DeclaredBytes is null for unavailable size metadata; a positive size is checked in the isolated decoder.</remarks>
public sealed record DocumentImage(int ImageId, int DocumentId, string Format, int DeclaredPages,
    IReadOnlyList<string> ArchiveRoots, int StoredQuarterTurns, long? DeclaredBytes = null)
{
    /// <summary>Captured read namespace for technical routing; simulator IDs cannot fall through to native archive naming.</summary>
    /// <remarks>Set by Application before rendering. This is provenance, not permission; current providers still reauthorize.</remarks>
    public DocumentReadContext? ReadOrigin { get; init; }
    /// <summary>Unique admitted content generation, retained by page/rotation copies and replaced on explicit reload.</summary>
    public Guid SourceGeneration { get; init; } = Guid.NewGuid();
    /// <summary>Authorized catalog revision; file timestamps are not treated as distributed revision evidence.</summary>
    public DocumentImageMetadata? SourceRevision { get; init; }
    /// <summary>Image-load lifetime; page cancellation never owns the shared source admission.</summary>
    public CancellationToken SourceLifetime { get; init; }
}

/// <summary>Looks up the main image while preserving document/folder visibility and stored page rotation.</summary>
public interface IDocumentImageCatalog
{
    /// <summary>Compatibility providers hydrate every rotation during admission; SQL adapters override with one set read.</summary>
    async Task<IReadOnlyDictionary<int,int>> ReadMainImageRotationsAsync(DocumentReadContext context,DocumentImage image,CancellationToken token)
    {
        if(image.DeclaredPages is < 1 or > DocumentEditingState.MaximumPages) throw new InvalidDataException("Invalid main image page count.");
        var result = new Dictionary<int,int>();
        if(image.StoredQuarterTurns != 0) result.Add(0,image.StoredQuarterTurns);
        for(int page=1;page<image.DeclaredPages;page++) {
            var row=await FindMainImageInContextAsync(context,image.DocumentId,page,token).ConfigureAwait(false);
            if(row is null || row.ImageId != image.ImageId || row.DocumentId != image.DocumentId || row.Format != image.Format || row.DeclaredPages != image.DeclaredPages || row.StoredQuarterTurns is < 0 or > 3) throw new DocumentContentException("Main image changed during load.");
            if(row.StoredQuarterTurns != 0) result.Add(page,row.StoredQuarterTurns);
        }
        return result;
    }
    /// <summary>Returns null for no image/no visible copy; the provider rechecks authorization on every call.</summary>
    Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int documentId, int pageIndex, CancellationToken cancellationToken);
    /// <summary>Rechecks the shared viewer's typed read context; unsupported adapters must fail rather than invent work membership.</summary>
    Task<DocumentImage?> FindMainImageInContextAsync(DocumentReadContext context, int documentId, int pageIndex, CancellationToken cancellationToken)
        => context is WorkDocumentContext work ? FindMainImageAsync(work.Folder, documentId, pageIndex, cancellationToken)
        : throw new NotSupportedException("This image adapter does not support catalog reads.");
}

/// <summary>Port for bounded page renditions; production uses an owned decoder process outside the UI.</summary>
public interface IImagePageRenderer : IAsyncDisposable
{
    /// <summary>Transfers a new BGRA frame to the caller; cancellation closes owned work without changing the source file.</summary>
    Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken cancellationToken);
}

/// <summary>Optional source-native ROI capability; unsupported renderers never silently upscale an overview.</summary>
public interface IImageRegionRenderer
{
    /// <summary>Renders only a bounded source region under the same authorized source ownership as a page.</summary>
    Task<PageFrame> RenderRegionAsync(DocumentImage image, int pageIndex, int width, int height, int quarterTurns,
        PageRenderRegion region, CancellationToken token);
}

/// <summary>Safe preview failure understood by presentation; never carries a filename or raw codec/OS message.</summary>
public sealed class PreviewException(string message) : Exception(message);

/// <summary>Coordinates read-only main-image preview after metadata selection and on page/rotation changes.</summary>
/// <remarks>
/// Captures SQL visibility at image admission; page selection reuses that explicitly invalidated snapshot.
/// Does not mark messages read or register notifications.
/// Caller owns each Task; no UI context is required. Deadline is 30 seconds, renderer must honor cancellation.
/// Composition root owns/disposes the renderer after presentation requests have finished.
/// </remarks>
public sealed partial class DocumentPreview(IDocumentImageCatalog catalog, IImagePageRenderer renderer, ILogger<DocumentPreview> logger)
{
    /// <summary>Loads the currently authorized main image and a bounded page, or null if no visible image is available.</summary>
    public Task<PageFrame?> LoadAsync(WorkFolderKey folder, int documentId, int pageIndex, int width, int height,
        int quarterTurns, CancellationToken cancellationToken) => LoadInContextAsync(new WorkDocumentContext(folder), documentId, pageIndex, width, height, quarterTurns, cancellationToken);

    /// <summary>Loads a page from the admitted work/catalog snapshot; owns no UI resources.</summary>
    public async Task<PageFrame?> LoadInContextAsync(DocumentReadContext context, int documentId, int pageIndex, int width, int height,
        int quarterTurns, CancellationToken cancellationToken)
    {
        if (documentId <= 0 || pageIndex < 0 || quarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(documentId));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["DocumentId"] = documentId, ["PageIndex"] = pageIndex });
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        logger.LogInformation("Preview started");
        try
        {
            var admitted = await PreparedMainImageAsync(context,documentId,linked.Token).ConfigureAwait(false);
            var snapshot = await admitted.Load.ConfigureAwait(false);
            var image = snapshot.Image;
            using var displayLifetime=CancellationTokenSource.CreateLinkedTokenSource(linked.Token,admitted.Lifetime);
            var displayToken=displayLifetime.Token;
            displayToken.ThrowIfCancellationRequested();
            linked.Token.ThrowIfCancellationRequested();
            if (image is null) { outcome = "NoVisibleImage"; return null; }
            if (image.DocumentId != documentId || image.StoredQuarterTurns is < 0 or > 3) throw new InvalidDataException("Invalid image metadata.");
            if(pageIndex >= image.DeclaredPages) throw new DocumentContentException("Page outside loaded image.");
            int stored = snapshot.Rotations.GetValueOrDefault(pageIndex);
            var frame = await renderer.RenderAsync(image with { ReadOrigin = context, StoredQuarterTurns=stored }, pageIndex, width, height,
                (quarterTurns + stored) % 4, displayToken).ConfigureAwait(false);
            lock(mainSync) if(!mainLoads.TryGetValue((context,documentId),out var current) || !ReferenceEquals(current,admitted)) throw new OperationCanceledException("Main display invalidated.");
            linked.Token.ThrowIfCancellationRequested(); outcome = "Completed"; return frame;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new PreviewException("Время ожидания страницы истекло."); }
        catch (Exception error) { logger.LogError(error, "Preview failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Preview ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
