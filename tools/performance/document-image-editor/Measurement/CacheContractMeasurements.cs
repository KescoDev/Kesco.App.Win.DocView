using System.IO;
using System.Reflection;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.EditorPerf.Measurement;

/// <summary>Runs one capacity-parametric contract against the actual pinned draft LRU through read-only reflection.</summary>
/// <remarks>Capacity 1 demonstrates the proposed current-frame policy; it is not the baseline disabled-cache setting.
/// Baseline OFF is checked separately and still bypasses its full-page bucket. No production default is changed.
/// Pixel arrays are immutable borrowed references. Authority, cancellation and late publication belong to the
/// real session and are exercised separately by supervised native/WPF lifecycle scenarios, not simulated here.</remarks>
internal static class CacheContractMeasurements
{
    internal static async Task RunAsync(string root)
    {
        using var journal = new Journal(root, "cache-contract");
        var view = new EditingAnnotationView();
        Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
        var pages = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid()).ToArray();
        foreach (int capacity in new[] { 1, 3, 8 })
        {
            var cache = new BaselineCache(new(Enabled: true, MaximumBytes: 256 * 1024, MaximumEntries: capacity));
            var checkedFrame = await journal.MeasureAsync("synthetic-cache-contract", "same-lru-capacity-" + capacity, 0, () =>
            {
                PageFrame displayed = Frame(64);
                object first = cache.Key(owner, pages[0], 0, view);
                cache.Put(first, displayed); Require(ReferenceEquals(cache.Get(first), displayed));
                for (int i = 1; i <= capacity; i++) cache.Put(cache.Key(owner, pages[i], 0, view), Frame(64));
                Require(cache.Get(first) is null); // A→B→A loses A when capacity is one; n entries evict the oldest.
                Require(cache.Stats() == (capacity * 64L * 64 * 4, capacity));
                object recent = cache.Key(owner, pages[1], 0, view);
                Require(cache.Get(recent) is not null); // Touch makes page 1 newest.
                cache.Put(first, displayed);
                if (capacity > 1) Require(cache.Get(recent) is not null);
                Require(cache.Get(cache.Key(owner, pages[0], 1, view)) is null);
                Require(cache.Get(cache.Key(other, pages[0], 0, view)) is null);
                Require(cache.Get(cache.Key(owner, pages[0], 0, new EditingAnnotationView())) is null);
                Require(cache.Get(cache.Key(owner, pages[0], 0, view, width: 63)) is null);
                cache.Put(cache.Key(owner, pages[11], 0, view, width: 300), Frame(300));
                Require(cache.Get(cache.Key(owner, pages[11], 0, view, width: 300)) is null); // Oversize never retained.
                cache.RemoveOwner(owner); Require(cache.Stats() == (0L, 0));
                Require(displayed.Pixels.Length == 16384); // Eviction never invalidates a borrowed displayed frame.
                return Task.FromResult<PageFrame?>(Frame(1));
            });
            if (checkedFrame is null) throw new InvalidDataException();
            journal.Evidence(new { Scenario = "shared-full-page-lru-policy", Capacity = capacity, MaximumBytes = 256 * 1024,
                ActualEngine = "pinned-EditingRenditionCache", ProductionOffIsBypass = true, ProposedOffCapacity = 1,
                RemainingEntries = cache.Stats().Count, RemainingBytes = cache.Stats().Bytes });
        }
        var checkedOwners = await journal.MeasureAsync("synthetic-cache-contract", "byte-bound-owner-isolation-thumbnail-independence", 0, () =>
        {
            var cache = new BaselineCache(new(Enabled: true, MaximumBytes: 16384, MaximumEntries: 8));
            cache.Put(cache.Key(owner, pages[0], 0, view), Frame(64));
            cache.Put(cache.Key(other, pages[1], 0, view), Frame(64));
            Require(cache.Stats() == (16384L, 1)); Require(cache.Get(cache.Key(owner, pages[0], 0, view)) is null);
            cache.RemoveOwner(owner); Require(cache.Get(cache.Key(other, pages[1], 0, view)) is not null);
            object thumbnail = cache.Key(owner, pages[0], 0, view, purpose: DocumentRenderPurpose.Thumbnail);
            cache.Put(thumbnail, Frame(64)); Require(cache.Stats(DocumentRenderPurpose.Thumbnail) == (16384L, 1));
            cache.RemoveOwner(other); Require(cache.Stats() == (0L, 0)); Require(cache.Get(thumbnail) is not null);
            cache.RemoveOwner(owner); Require(cache.Stats(DocumentRenderPurpose.Thumbnail) == (0L, 0));
            var disabled = new BaselineCache(new(Enabled: false));
            Require(disabled.Capture(owner, pages[0], 0, view, DocumentRenderPurpose.Page, 64) is null);
            Require(disabled.Capture(owner, pages[0], 0, view, DocumentRenderPurpose.Thumbnail, 64) is not null);
            return Task.FromResult<PageFrame?>(Frame(1));
        });
        if (checkedOwners is null) throw new InvalidDataException();
    }

    private static PageFrame Frame(int edge) => new(12, edge, edge, new byte[edge * edge * 4], 0);
    private static void Require(bool valid) { if (!valid) throw new InvalidDataException(); }

    /// <summary>Reflection adapter exposes only actual cache contracts without compiling or editing internal product sources.</summary>
    private sealed class BaselineCache
    {
        private static readonly Type Type = typeof(DocumentEditingSessionFactory).Assembly.GetType("DocView.Application.EditingRenditionCache", true)!;
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly object instance;
        internal BaselineCache(DocumentFullPageCacheOptions options) => instance = Type.GetConstructors(Flags).Single().Invoke([options]);
        internal object? Capture(Guid owner, Guid page, long revision, EditingAnnotationView view, DocumentRenderPurpose purpose, int width) =>
            Call("Capture", owner, new RenderEditingPage(page, revision, width, width, view, purpose), view);
        internal object Key(Guid owner, Guid page, long revision, EditingAnnotationView view, int width = 64, DocumentRenderPurpose purpose = DocumentRenderPurpose.Page) =>
            Capture(owner, page, revision, view, purpose, width) ?? throw new InvalidOperationException();
        internal PageFrame? Get(object key)
        {
            object?[] args = [key, null]; bool hit = (bool)Type.GetMethod("TryGet", Flags)!.Invoke(instance, args)!;
            return hit ? (PageFrame?)args[1] : null;
        }
        internal void Put(object key, PageFrame frame) => Call("Put", key, frame);
        internal void RemoveOwner(Guid owner) => Call("RemoveOwner", owner);
        internal (long Bytes, int Count) Stats(DocumentRenderPurpose purpose = DocumentRenderPurpose.Page) => ((long, int))Call("Stats", purpose)!;
        private object? Call(string name, params object?[] args) => Type.GetMethod(name, Flags)!.Invoke(instance, args);
    }
}
