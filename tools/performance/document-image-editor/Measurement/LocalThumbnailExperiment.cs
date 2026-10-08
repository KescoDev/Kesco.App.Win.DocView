using System.IO;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;

namespace DocView.EditorPerf.Measurement;

/// <summary>Benchmark-local per-page immutable thumbnail identity experiment, never a production adapter.</summary>
/// <remarks>The real session still checks graph revision and authority before/after every request. Exact source seal is
/// checked before reuse. Full-page requests always use the baseline. Budget matches baseline thumbnails: 16 MiB/64 entries.
/// It deliberately does not change baseline VM invalidation or WPF bitmap creation, allowing separate attribution.</remarks>
internal sealed class LocalThumbnailExperiment(ProcessEditingArtifactProvider provider)
{
    private sealed record Key(Guid Source, EditingPage Page, EditingPageAnnotations? Annotations, EditingAnnotationView View, int Width, int Height);
    private sealed record Entry(Key Key, PageFrame Frame);
    private readonly LinkedList<Entry> entries = [];
    private readonly Dictionary<Key, LinkedListNode<Entry>> index = [];
    private long bytes;
    internal int Hits { get; private set; }
    internal async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view,
        int width, int height, CancellationToken token, Action native)
    {
        if (width != 240 || height != 320) { native(); return await provider.RenderAsync(source, page, annotations, view, width, height, token); }
        token.ThrowIfCancellationRequested();
        var key = new Key(source.Id, page, annotations, view, width, height);
        if (!await provider.IsCacheSourceCurrentAsync(source, token)) throw new InvalidDataException();
        if (index.TryGetValue(key, out var found))
        {
            token.ThrowIfCancellationRequested(); var result = found.Value.Frame; entries.Remove(found); entries.AddFirst(found); Hits++; return result;
        }
        native(); var frame = await provider.RenderAsync(source, page, annotations, view, width, height, token);
        token.ThrowIfCancellationRequested();
        index.Add(key, entries.AddFirst(new Entry(key, frame))); bytes += frame.Pixels.LongLength;
        while (bytes > 16L * 1024 * 1024 || entries.Count > 64)
        { bytes -= entries.Last!.Value.Frame.Pixels.LongLength; index.Remove(entries.Last.Value.Key); entries.RemoveLast(); }
        return frame;
    }
}
