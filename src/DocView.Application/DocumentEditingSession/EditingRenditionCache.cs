using System.Runtime.CompilerServices;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Ограниченные пиксели черновиков во владении фабрики, общие для владельцев, с отдельными лимитами полных страниц и миниатюр.</summary>
/// <remarks>Session consumers serialize their own actions; the bucket locks coordinate different owners.
/// Keys retain only opaque identities, never annotation strings/history. View snapshots are immutable and
/// weakly identified for full pages only. Base thumbnails use physical source/page identity, independent of layers and global revision. Put transfers an immutable
/// frame reference; callers borrow and must not modify Pixels. No permissions, IO, prefetch or timer lives
/// here. Sessions validate their source seal/authority; full entries retire on revision, both buckets on availability/close.</remarks>
internal sealed class EditingRenditionCache
{
    internal readonly record struct Key(Guid Owner, Guid Page, long Revision, Guid View, int Width, int Height, DocumentRenderPurpose Purpose,
        EditingRectangle? SourceRegion = null, BaseIdentity? Base = null);
    internal sealed record BaseIdentity(Guid Artifact, int SourcePage, EditingPageGeometry Geometry, EditingPageTransform Transform,
        EditingRectangle Crop, bool Included, EditingColorMode Color);
    private sealed class ViewIdentity { internal Guid Id { get; } = Guid.NewGuid(); }
    private readonly ConditionalWeakTable<EditingAnnotationView, ViewIdentity> views = new();
    private readonly Bucket pages;
    private readonly Bucket thumbnails = new(ThumbnailProfile.CacheBytes, ThumbnailProfile.CacheEntries);
    internal bool Enabled { get; }

    internal EditingRenditionCache(DocumentFullPageCacheOptions? options)
    {
        options ??= new();
        if (options.MaximumBytes is < 4 or > 256L * 1024 * 1024 || options.MaximumEntries is < 1 or > 64)
            throw new ArgumentOutOfRangeException(nameof(options));
        Enabled = options.Enabled; pages = new(options.MaximumBytes, options.MaximumEntries);
    }

    /// <summary>Фиксирует только точную неизменную идентичность представления; при отключённом кэше полных страниц даже слабая таблица идентичности не заполняется.</summary>
    internal Key? Capture(Guid owner, RenderEditingPage request, EditingAnnotationView view, EditingPage page) =>
        request.Purpose == DocumentRenderPurpose.Page && !Enabled ? null :
            request.Purpose == DocumentRenderPurpose.Thumbnail
                ? new(owner, request.Page, 0, Guid.Empty, request.MaxWidth, request.MaxHeight, request.Purpose, Base: new(page.ArtifactId, page.SourcePageIndex, page.Geometry, page.Transform, page.Crop, page.IsIncluded, page.Color))
                : new(owner, request.Page, request.ExpectedRevision, views.GetValue(view, static _ => new()).Id, request.MaxWidth, request.MaxHeight, request.Purpose, request.SourceRegion);

    internal bool TryGet(Key key, out PageFrame? frame) => Select(key.Purpose).TryGet(key, out frame);
    internal void Put(Key key, PageFrame frame)
    {
        if (key.Purpose == DocumentRenderPurpose.Thumbnail && frame.Purpose != PageRenderPurpose.Thumbnail) throw new InvalidDataException("Layered frame cannot populate thumbnail cache.");
        Select(key.Purpose).Put(key, frame);
    }
    internal void Remove(Key key) => Select(key.Purpose).Remove(key);
    internal (long Bytes, int Count) Stats(DocumentRenderPurpose purpose) => Select(purpose).Stats;
    /// <summary>Освобождает устаревшие и закрытые кадры только одного владельца; независимые открытые документы остаются в кэше.</summary>
    internal void RemoveOwner(Guid owner) { pages.RemoveOwner(owner); thumbnails.RemoveOwner(owner); }
    internal void RemoveFullPages(Guid owner) => pages.RemoveOwner(owner);
    internal void RemoveThumbnails(Guid owner) => thumbnails.RemoveOwner(owner);
    private Bucket Select(DocumentRenderPurpose purpose) => purpose switch
    {
        DocumentRenderPurpose.Page => pages,
        DocumentRenderPurpose.Thumbnail => thumbnails,
        _ => throw new ArgumentOutOfRangeException(nameof(purpose))
    };

    /// <summary>Один точный лимит LRU по байтам и записям; блокировки защищают только словарь, список и учёт, но не работу неуправляемого кода и внешние вызовы.</summary>
    private sealed class Bucket(long maximumBytes, int maximumEntries)
    {
        private sealed record Entry(Key Key, PageFrame Frame);
        private readonly object sync = new();
        private readonly Dictionary<Key, LinkedListNode<Entry>> entries = [];
        private readonly LinkedList<Entry> order = new();
        private long bytes;
        internal (long Bytes, int Count) Stats { get { lock (sync) return (bytes, entries.Count); } }
        internal bool TryGet(Key key, out PageFrame? frame)
        {
            lock (sync)
            {
                if (!entries.TryGetValue(key, out var node)) { frame = null; return false; }
                order.Remove(node); order.AddFirst(node); frame = node.Value.Frame; return true;
            }
        }
        internal void Put(Key key, PageFrame frame)
        {
            if (frame.Width < 1 || frame.Height < 1 || (long)frame.Width * frame.Height > PageProtocol.MaxPixels ||
                frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4) throw new InvalidDataException("Invalid draft cache frame.");
            lock (sync)
            {
                // Сохраняем одно текущее базовое отображение на страницу, как прежний PageModel.
                // Повторные правки не должны расходовать запас хранения документа на устаревшие преобразования.
                if (key.Purpose == DocumentRenderPurpose.Thumbnail)
                    foreach (var obsolete in entries.Keys.Where(candidate => candidate.Owner == key.Owner && candidate.Page == key.Page && candidate != key).ToArray())
                        RemoveLocked(obsolete);
                RemoveLocked(key);
                if (frame.Pixels.LongLength > maximumBytes) return;
                var node = order.AddFirst(new Entry(key, frame)); entries.Add(key, node); bytes += frame.Pixels.LongLength;
                while (bytes > maximumBytes || entries.Count > maximumEntries) RemoveLocked(order.Last!.Value.Key);
            }
        }
        internal void Remove(Key key) { lock (sync) RemoveLocked(key); }
        internal void RemoveOwner(Guid owner)
        {
            lock (sync)
                foreach (var key in entries.Keys.Where(key => key.Owner == owner).ToArray()) RemoveLocked(key);
        }
        private void RemoveLocked(Key key)
        {
            if (!entries.Remove(key, out var node)) return;
            order.Remove(node); bytes -= node.Value.Frame.Pixels.LongLength;
        }
    }
}
