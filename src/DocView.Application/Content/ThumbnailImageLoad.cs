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

/// <summary>Prepared source and sparse rotations belonging to one explicitly invalidated image load.</summary>
public sealed class ThumbnailImageLoad
{
    /// <summary>Maximum pages in one parameterized read, comfortably below SQL Server's parameter limit.</summary>
    public const int MaximumBatch = 128;
    internal DocumentImage Source { get; }
    internal DocumentImageMetadata Metadata { get; }
    internal ConcurrentDictionary<int, int> Rotations { get; } = new();
    internal SemaphoreSlim Gate { get; } = new(1, 1);
    private readonly object creator;
    private readonly CancellationToken initialToken;
    private int initialConsumed;
    internal ThumbnailImageLoad(DocumentImage source, DocumentImageMetadata metadata, object creator, CancellationToken initialToken)
    { Source = source; Metadata = metadata; this.creator = creator; this.initialToken = initialToken; }
    internal bool ConsumeInitialPage(object owner, DocumentReadContext context, DocumentImageMetadata metadata, int page, CancellationToken token) =>
        page == 0 && token.CanBeCanceled && token == initialToken && ReferenceEquals(creator, owner) && Source.ReadOrigin == context &&
        Metadata == metadata && Interlocked.CompareExchange(ref initialConsumed, 1, 0) == 0;
    /// <summary>Returns prepared rotation; missing knowledge is never inferred as zero.</summary>
    public int Rotation(int page) => Rotations.TryGetValue(page, out var value) ? value : throw new InvalidOperationException("Rotation was not prepared.");
    /// <summary>Reads only an already prepared rotation, without inferring missing values or performing IO.</summary>
    public bool TryRotation(int page, out int rotation) => Rotations.TryGetValue(page, out rotation);
}

public sealed partial class DocumentContentCatalog
{
    /// <summary>Checks the selected source once, then freezes archive roots for this image-load lifetime.</summary>
    public Task<ThumbnailImageLoad> PrepareThumbnailsAsync(DocumentReadContext context, DocumentImageMetadata expected, CancellationToken token)
        => Run("Content.ThumbnailImageLoad", async ct =>
        {
            var current = await RevalidatePageAsync(context, expected, 0, ct).ConfigureAwait(false);
            var copies = await locations.ReadAsync(context, expected.DocumentId, expected.ImageId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (copies is null) throw new DocumentContentException("Доступ к изображению отозван.");
            if (copies.Count is 0 or > MaximumCopies || copies.Any(x => x.ArchiveId <= 0 || string.IsNullOrWhiteSpace(x.Root)) ||
                copies.Select(x => x.ArchiveId).Distinct().Count() != copies.Count) throw new InvalidDataException("Invalid image copies.");
            var image = new DocumentImage(expected.ImageId, expected.DocumentId, expected.Format, expected.Pages,
                copies.OrderByDescending(x => x.IsLocal).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ArchiveId)
                    .Select(x => x.Root).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), current.StoredQuarterTurns,
                expected.Bytes > 0 ? expected.Bytes : null) { ReadOrigin = context };
            var loaded = new ThumbnailImageLoad(image, expected, this, token);
            loaded.Rotations.TryAdd(0, current.StoredQuarterTurns);
            return loaded;
        }, token);

    /// <summary>Serializes overlapping sparse reads; only missing physical pages reach the provider.</summary>
    public Task PrepareThumbnailRotationsAsync(ThumbnailImageLoad loaded, IReadOnlyList<int> pages, CancellationToken token)
        => Run("Content.ThumbnailRotations", async ct =>
        {
            if (pages.Count > ThumbnailImageLoad.MaximumBatch + 2 || pages.Any(x => x < 0 || loaded.Metadata.Pages > 0 && x >= loaded.Metadata.Pages))
                throw new ArgumentException("Invalid rotation demand.");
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
        => Run("Content.ThumbnailDecode", async ct =>
        {
            int effective = (rotation + loaded.Rotation(page)) % 4;
            if (rotation is < 0 or > 3 || page < 0) throw new ArgumentOutOfRangeException(nameof(page));
            if (renderer is not IThumbnailImagePageRenderer thumbnails) throw new NotSupportedException("Base-only thumbnail renderer is required.");
            var frame = await thumbnails.RenderThumbnailAsync(loaded.Source with { StoredQuarterTurns = loaded.Rotation(page) }, page, 240, 320, effective, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (frame.Purpose != PageRenderPurpose.Thumbnail || frame.PageCount <= page || frame.Width is < 1 or > 240 || frame.Height is < 1 or > 320 ||
                frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4) throw new InvalidDataException("Invalid base thumbnail frame.");
            if (frame.SourceGeometry is { } geometry)
            {
                geometry.Validate();
                if (geometry.PageIndex != page || geometry.QuarterTurns != effective || geometry.Space != (loaded.Metadata.Format == "PDF" ? "PdfPoints" : "Pixels"))
                    throw new InvalidDataException("Invalid thumbnail source geometry.");
            }
            return frame;
        }, token);
}
