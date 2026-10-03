using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Internal startup policy for bounded full-page repeat-opening cache; no UI setting is required.</summary>
public sealed record DocumentFullPageCacheOptions(bool Enabled = false, long MaximumBytes = 128L * 1024 * 1024, int MaximumEntries = 8);
/// <summary>Rendition purpose separates the full-page cache from the visible-thumbnail cache.</summary>
public enum DocumentRenderPurpose
{
    /// <summary>Requested bounded page frame for the large viewer.</summary>
    Page,
    /// <summary>Visible thumbnail; its independent viewport cache owns reuse.</summary>
    Thumbnail
}
/// <summary>Optional technical evidence validator; absence/unknown evidence means fresh decode, never a simulated cache hit.</summary>
public interface IImagePageCacheValidator
{
    /// <summary>Checks the same physical copy under a finite native-worker deadline without decoding the whole page.</summary>
    /// <remarks>Application already rechecks DB authority. This port alone grants no access; caller owns/awaits
    /// the task and adapter owns/drains its worker. Metadata evidence is not a content hash.</remarks>
    Task<bool> IsSourceCurrentAsync(DocumentImage image, PageFrame cached, CancellationToken token);
}

/// <summary>Application-lifetime bounded full-page cache with generation invalidation and explicit startup disable.</summary>
/// <remarks>Registry owns lifetime. Catalog must validate current DB authority/revision/rotation and physical
/// source evidence before borrowing a frame. One cache for all views, 128 MiB/eight entries by default; no IO,
/// prefetch, timers, user controls or native resources. Frames remain immutable by contract. Invalidation releases
/// only cache references, not the frame still displayed by a View. Disabled mode never looks up or populates.</remarks>
public sealed class DocumentFullPageCache
{
    private readonly DocumentRenditionCache pixels;
    // Protects generation comparison plus LRU mutation, including completion of a decode begun before close.
    private readonly object sync = new();
    private long generation;
    /// <summary>Immutable internal policy captured before the application starts; changing config requires restart.</summary>
    public bool Enabled { get; }
    /// <summary>Current cached bytes, excluding displayed View buffers.</summary>
    public long Bytes => pixels.Bytes;
    /// <summary>Current number of retained full-page frames.</summary>
    public int Count => pixels.Count;
    /// <summary>Creates one explicit memory budget; configuration supplies only the enable flag in normal composition.</summary>
    public DocumentFullPageCache(DocumentFullPageCacheOptions? options = null)
    {
        options ??= new();
        if (options.MaximumBytes is < 4 or > 256L * 1024 * 1024 || options.MaximumEntries is < 1 or > 64)
            throw new ArgumentOutOfRangeException(nameof(options));
        Enabled = options.Enabled; pixels = new(options.MaximumBytes, options.MaximumEntries);
    }
    /// <summary>Captured before any dependency await; a retired generation cannot repopulate the cache afterwards.</summary>
    public long Generation { get { lock (sync) return generation; } }
    /// <summary>Borrows only this still-active generation's frame; subsequent current-source validation remains mandatory.</summary>
    public bool TryGet(DocumentRenditionKey key, long expectedGeneration, out PageFrame? frame)
    {
        lock (sync)
        {
            if (!Enabled || expectedGeneration != generation) { frame = null; return false; }
            return pixels.TryGet(key, out frame);
        }
    }
    /// <summary>Retains only valid source-evidenced frames from the current generation; unknown evidence is not cached.</summary>
    public void Put(DocumentRenditionKey key, PageFrame frame, long expectedGeneration)
    {
        lock (sync)
        {
            if (!Enabled || expectedGeneration != generation || frame.SourceEvidence is not { CopyId: var copy, Stamp: { IsValid: true } } || copy == Guid.Empty) return;
            pixels.Put(key, frame);
        }
    }
    /// <summary>Invalidates stale file evidence for one exact rendition before fresh decode.</summary>
    public void Remove(DocumentRenditionKey key) { lock (sync) pixels.Remove(key); }
    /// <summary>Releases closed origin/document entries and rejects already-running old-generation insertions.</summary>
    public void Remove(DocumentReadContext context, int documentId)
    { lock (sync) { generation++; pixels.Remove(context, documentId); } }
    /// <summary>Releases all cache references during registry shutdown.</summary>
    public void Clear() { lock (sync) { generation++; pixels.Clear(); } }
}
