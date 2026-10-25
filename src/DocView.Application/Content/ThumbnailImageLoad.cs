using DocView.Domain;
using System.Collections.Concurrent;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Reads only stored rotations for an already loaded source. Page indices are zero-based.</summary>
public interface IDocumentPageRotationReader
{
    /// <summary>Returns complete successful results; absent rows mean zero. Errors/cancellation must propagate.</summary>
    Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int imageId, IReadOnlyList<int> pages, CancellationToken token);
}

/// <summary>Image-load rotation read, independent of the number of visible pages.</summary>
public interface IDocumentImageRotationReader
{
    Task<IReadOnlyDictionary<int, int>> ReadImageRotationsAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token);
}

/// <summary>Prepared source and sparse rotations belonging to one explicitly invalidated image load.</summary>
public sealed class ThumbnailImageLoad
{
    /// <summary>Maximum pages in one parameterized read, comfortably below SQL Server's parameter limit.</summary>
    public const int MaximumBatch = 128;
    internal DocumentImage Source { get; }
    internal DocumentImageMetadata Metadata { get; }
    private int observedPageCount;
    internal int ObservedPageCount => Volatile.Read(ref observedPageCount);
    public int DisplayPageCount => ObservedPageCount is > 0 and var observed ? observed : Metadata.Pages;
    internal void ObservePageCount(int count) { if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count)); Volatile.Write(ref observedPageCount, count); }
    internal ConcurrentDictionary<int, int> Rotations { get; } = new();
    internal SemaphoreSlim Gate { get; } = new(1, 1);
    internal bool AllRotationsPrepared { get; set; }
    internal IDocumentImageDisplayOverlays? Overlays { get; set; }
    private readonly CancellationTokenSource displayLifetime = new();
    internal CancellationToken Lifetime => displayLifetime.Token;
    /// <summary>Whether this admitted RAM snapshot remains current; inspecting it never performs IO.</summary>
    public bool IsCurrent => !displayLifetime.IsCancellationRequested;
    internal void Invalidate() => displayLifetime.Cancel();
    private readonly object creator;
    private readonly CancellationToken initialToken;
    private int initialConsumed;
    internal ThumbnailImageLoad(DocumentImage source, DocumentImageMetadata metadata, object creator, CancellationToken initialToken)
    { Source = source with { SourceLifetime = displayLifetime.Token }; Metadata = metadata; this.creator = creator; this.initialToken = initialToken; }
    internal bool ConsumeInitialPage(object owner, DocumentReadContext context, DocumentImageMetadata metadata, int page, CancellationToken token) =>
        page == 0 && token.CanBeCanceled && token == initialToken && ReferenceEquals(creator, owner) && Source.ReadOrigin == context &&
        Metadata == metadata && Interlocked.CompareExchange(ref initialConsumed, 1, 0) == 0;
    /// <summary>Returns prepared rotation; missing knowledge is never inferred as zero.</summary>
    public int Rotation(int page) => Rotations.TryGetValue(page, out var value) ? value : AllRotationsPrepared ? 0 : throw new InvalidOperationException("Rotation was not prepared.");
    /// <summary>Reads only an already prepared rotation, without inferring missing values or performing IO.</summary>
    public bool TryRotation(int page, out int rotation) { if(Rotations.TryGetValue(page, out rotation)) return true; return AllRotationsPrepared; }
}

public sealed partial class DocumentContentCatalog
{
    /// <summary>Checks the selected source once, then freezes archive roots for this image-load lifetime.</summary>
    private Task<ThumbnailImageLoad> LoadDisplaySourceAsync(DocumentReadContext context, DocumentImageMetadata expected, CancellationToken token)
        => Run("Content.ThumbnailImageLoad", async ct =>
        {
            ValidateImage(expected, expected.DocumentId);
            var current = await reader.ReadPageAsync(context, expected.DocumentId, expected.ImageId, 0, ct).ConfigureAwait(false);
            if(current is null) throw new DocumentContentException("Доступ к изображению отозван.");
            if(current.Image != expected || current.StoredQuarterTurns is < 0 or > 3) throw new DocumentContentException("Изображение изменилось. Обновите документ.");
            var copies = await locations.ReadAsync(context, expected.DocumentId, expected.ImageId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (copies is null) throw new DocumentContentException("Доступ к изображению отозван.");
            if (copies.Count is 0 or > MaximumCopies || copies.Any(x => x.ArchiveId <= 0 || string.IsNullOrWhiteSpace(x.Root)) ||
                copies.Select(x => x.ArchiveId).Distinct().Count() != copies.Count) throw new InvalidDataException("Invalid image copies.");
            var image = new DocumentImage(expected.ImageId, expected.DocumentId, expected.Format, expected.Pages,
                copies.OrderByDescending(x => x.IsLocal).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ArchiveId)
                    .Select(x => x.Root).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), current.StoredQuarterTurns,
                expected.Bytes > 0 ? expected.Bytes : null) { ReadOrigin = context, SourceRevision = expected };
            var loaded = new ThumbnailImageLoad(image, expected, this, token);
            loaded.Rotations.TryAdd(0, current.StoredQuarterTurns);
            if(reader is IDocumentImageRotationReader complete) {
                var values = await complete.ReadImageRotationsAsync(context, expected, ct).ConfigureAwait(false);
                if(values.Count > DocumentEditingState.MaximumPages || values.Any(x => x.Key < 0 || x.Key >= DocumentEditingState.MaximumPages || x.Value is < 0 or > 3)) throw new InvalidDataException("Invalid image rotations.");
                if(values.GetValueOrDefault(0) != current.StoredQuarterTurns) throw new DocumentContentException("Поворот изображения изменился. Обновите документ.");
                foreach(var value in values) loaded.Rotations[value.Key] = value.Value;
                loaded.AllRotationsPrepared = true;
            } else if(reader is IDocumentPageRotationReader) {
                // Compatibility ports may be in-memory. SQL production implements the image-level reader above.
                if(expected.Pages <= 0) throw new NotSupportedException("Complete rotations are required for unknown page count.");
                foreach(var chunk in Enumerable.Range(0, expected.Pages).Chunk(ThumbnailImageLoad.MaximumBatch))
                    await PrepareThumbnailRotationsAsync(loaded, chunk, ct).ConfigureAwait(false);
                loaded.AllRotationsPrepared = true;
            } else if(expected.Pages is 0 or 1) loaded.AllRotationsPrepared = true;
            else throw new NotSupportedException("Complete image rotation provider is required.");
            if(overlays is IDocumentImageDisplayOverlayLoader overlayLoader)
                loaded.Overlays = await overlayLoader.LoadDisplayOverlaysAsync(context, expected, ct).ConfigureAwait(false);
            else if(overlays is not null) throw new NotSupportedException("Prepared image overlays are required.");
            ct.ThrowIfCancellationRequested();
            return loaded;
        }, token);

    /// <summary>Serializes overlapping sparse reads; only missing physical pages reach the provider.</summary>
    public Task PrepareThumbnailRotationsAsync(ThumbnailImageLoad loaded, IReadOnlyList<int> pages, CancellationToken token)
        => Run("Content.ThumbnailRotations", async ct =>
        {
            if (pages.Count > ThumbnailImageLoad.MaximumBatch + 2 || pages.Any(x => x < 0 || loaded.DisplayPageCount > 0 && x >= loaded.DisplayPageCount))
                throw new ArgumentException("Invalid rotation demand.");
            if(loaded.AllRotationsPrepared) return true;
            await loaded.Gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var missing = pages.Distinct().Where(x => !loaded.Rotations.ContainsKey(x)).ToArray();
                if (missing.Length == 0) return true;
                if (reader is not IDocumentPageRotationReader rotations) throw new NotSupportedException("Batch rotation provider is required.");
                // Validate every chunk before publishing any part of the requested group.
                var pending = new Dictionary<int, int>();
                foreach (var chunk in missing.Chunk(ThumbnailImageLoad.MaximumBatch))
                {
                    var result = await rotations.ReadRotationsAsync(loaded.Metadata.ImageId, chunk, ct).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    if (result.Any(x => !chunk.Contains(x.Key) || x.Value is < 0 or > 3)) throw new InvalidDataException("Invalid rotation batch.");
                    foreach (int page in chunk) pending.Add(page, result.GetValueOrDefault(page));
                }
                ct.ThrowIfCancellationRequested();
                if (loaded.Rotations.Count + pending.Count > DocumentEditingState.MaximumPages) throw new InvalidDataException("Rotation snapshot exceeds the existing source page budget.");
                foreach (var entry in pending) loaded.Rotations.TryAdd(entry.Key, entry.Value);
                return true;
            }
            finally { loaded.Gate.Release(); }
        }, token);

    /// <summary>Base-only decode from the selected image-load descriptor; performs no database reads.</summary>
    public Task<PageFrame> RenderThumbnailAsync(ThumbnailImageLoad loaded, int page, int rotation, CancellationToken token)
        => RenderThumbnailCoreAsync(loaded, page, rotation, default, token);

    /// <summary>Renders supersedable background demand while keeping source, owner and deadline cancellation hard.</summary>
    public Task<PageFrame> RenderBackgroundThumbnailAsync(ThumbnailImageLoad loaded, int page, int rotation,
        CancellationToken supersession, CancellationToken required)
        => RenderThumbnailCoreAsync(loaded, page, rotation, supersession, required);

    private Task<PageFrame> RenderThumbnailCoreAsync(ThumbnailImageLoad loaded, int page, int rotation,
        CancellationToken supersession, CancellationToken token)
        => Run("Content.ThumbnailDecode", async ct =>
        {
            int effective = (rotation + loaded.Rotation(page)) % 4;
            if (rotation is < 0 or > 3 || page < 0) throw new ArgumentOutOfRangeException(nameof(page));
            if (renderer is not IThumbnailImagePageRenderer thumbnails) throw new NotSupportedException("Base-only thumbnail renderer is required.");
            using var authority = CancellationTokenSource.CreateLinkedTokenSource(ct, loaded.Lifetime);
            using var demand = CancellationTokenSource.CreateLinkedTokenSource(authority.Token, supersession);
            ct = demand.Token; ct.ThrowIfCancellationRequested();
            var image = loaded.Source with { StoredQuarterTurns = loaded.Rotation(page) };
            var frame = renderer is IBackgroundImagePageRenderer background
                ? await background.RenderBackgroundThumbnailAsync(image, page, ThumbnailProfile.Width, ThumbnailProfile.Height, effective, supersession, authority.Token).ConfigureAwait(false)
                : await thumbnails.RenderThumbnailAsync(image, page, ThumbnailProfile.Width, ThumbnailProfile.Height, effective, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (frame.Purpose != PageRenderPurpose.Thumbnail || frame.PageCount <= page || frame.Width is < 1 or > ThumbnailProfile.Width || frame.Height is < 1 or > ThumbnailProfile.Height ||
                frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4) throw new InvalidDataException("Invalid base thumbnail frame.");
            if (frame.SourceGeometry is { } geometry)
            {
                geometry.Validate();
                if (geometry.PageIndex != page || geometry.QuarterTurns != effective || geometry.Space != (loaded.Metadata.Format == "PDF" ? "PdfPoints" : "Pixels"))
                    throw new InvalidDataException("Invalid thumbnail source geometry.");
            }
            return frame;
        }, token, supersession);
}
