using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Complete rendition identity: authority origin, image revision, page, display size and effective rotation.</summary>
public sealed record DocumentRenditionKey(DocumentReadContext Context, DocumentImageMetadata Revision, int PageIndex, int Width, int Height, int QuarterTurns,
    DocumentRenderPurpose Purpose = DocumentRenderPurpose.Page);

/// <summary>Bounded managed-pixel LRU used by document viewport consumers, independent of codecs and UI framework.</summary>
/// <remarks>Put transfers ownership of the immutable-by-contract frame into this cache; TryGet borrows it.
/// Consumers must never mutate Pixels and must revalidate authority/revision/rotation before a hit.
/// Eviction releases the cache's reference, not a frame still displayed by another owner. View buffers are separate
/// from this byte budget. No hidden timer, I/O, subscription or worker is owned here.</remarks>
public sealed class DocumentRenditionCache(long maximumBytes = 16 * 1024 * 1024, int maximumEntries = 64)
{
    // Protects dictionary/list agreement and exact cached pixel accounting across overlapping viewport consumers.
    private readonly object sync = new();
    private readonly Dictionary<DocumentRenditionKey, LinkedListNode<Entry>> entries = [];
    private readonly LinkedList<Entry> order = new();
    private long bytes;
    /// <summary>Currently cached bytes; excludes borrowed frames retained independently by a View.</summary>
    public long Bytes { get { lock (sync) return bytes; } }
    /// <summary>Number of bounded cached renditions.</summary>
    public int Count { get { lock (sync) return entries.Count; } }
    /// <summary>Borrows a frame and marks it recently used; call only after current-origin authorization.</summary>
    public bool TryGet(DocumentRenditionKey key, out PageFrame? frame)
    {
        lock (sync)
        {
            if (!entries.TryGetValue(key, out var node)) { frame = null; return false; }
            order.Remove(node); order.AddFirst(node); frame = node.Value.Frame; return true;
        }
    }
    /// <summary>Adopts a valid bounded rendition; an over-budget frame is displayed by its caller without entering the cache.</summary>
    public void Put(DocumentRenditionKey key, PageFrame frame)
    {
        if (maximumBytes <= 0 || maximumEntries <= 0) throw new InvalidOperationException("Invalid cache capacity.");
        if (key.Purpose == DocumentRenderPurpose.Thumbnail && frame.Purpose != PageRenderPurpose.Thumbnail)
            throw new InvalidDataException("Layered frame cannot enter a base-only thumbnail cache.");
        if (frame.Width <= 0 || frame.Height <= 0 || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4
            || (long)frame.Width * frame.Height > PageProtocol.MaxPixels) throw new InvalidDataException("Invalid cached frame.");
        lock (sync)
        {
            if (entries.Remove(key, out var previous)) { order.Remove(previous); bytes -= previous.Value.Frame.Pixels.LongLength; }
            if (frame.Pixels.LongLength > maximumBytes) return;
            var node = order.AddFirst(new Entry(key, frame)); entries.Add(key, node); bytes += frame.Pixels.LongLength;
            while (bytes > maximumBytes || entries.Count > maximumEntries)
            { var last = order.Last!; order.RemoveLast(); entries.Remove(last.Value.Key); bytes -= last.Value.Frame.Pixels.LongLength; }
        }
    }
    /// <summary>Releases all cached pixels after revocation/session closure; callers clear their displayed frames separately.</summary>
    public void Clear() { lock (sync) { entries.Clear(); order.Clear(); bytes = 0; } }
    /// <summary>Evicts only the rejected rendition after its source evidence changes.</summary>
    public void Remove(DocumentRenditionKey key)
    { lock (sync) { if (entries.Remove(key, out var node)) { order.Remove(node); bytes -= node.Value.Frame.Pixels.LongLength; } } }
    /// <summary>Releases one closed origin/document's entries without evicting unrelated windows' pixels.</summary>
    public void Remove(DocumentReadContext context, int documentId)
    {
        lock (sync)
        {
            foreach (var key in entries.Keys.Where(key => key.Context == context && key.Revision.DocumentId == documentId).ToArray())
                if (entries.Remove(key, out var node)) { order.Remove(node); bytes -= node.Value.Frame.Pixels.LongLength; }
        }
    }
    private sealed record Entry(DocumentRenditionKey Key, PageFrame Frame);
}
