using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Imaging.Contracts;

namespace DocView.EditorPerf.Measurement;

/// <summary>Isolates WPF collection reset versus stable rows and a byte-bounded frozen bitmap LRU.</summary>
/// <remarks>Real decoder pixels, synthetic 1000-row presentation. This is not the product editor or an end-to-end
/// edit speed claim. Pixel revisions deliberately preserve content so image identity/copies/layout are measured alone.</remarks>
internal static class UiPresentationExperiment
{
    internal static async Task RunAsync(string root, string worker)
    {
        using var journal = new Journal(root, "ui-presentation");
        await using var provider = NativeMeasurements.Provider(root, worker, journal);
        using var selection = provider.RegisterImport(Path.Combine(root, "corpus", "scan-1000.tif"));
        await using var source = await provider.OpenImportAsync(selection.Selection, default);
        var frames = new List<PageFrame>();
        var original = NativeMeasurements.Page(source);
        for (int n = 0; n < 5; n++) frames.Add(await provider.RenderAsync(source, original with { SourcePageIndex = n }, null, new(), 240, 320, default));
        foreach (bool stable in new[] { false, true })
        {
            var cache = new BitmapLru(); var lane = new Lane(cache, stable) { Width = 150, Height = 690, VerticalAlignment = VerticalAlignment.Top };
            Row[] rows = Enumerable.Range(0, 1000).Select(n => new Row(n, n < 5 ? frames[n] : null)).ToArray();
            lane.ItemsSource = rows;
            var window = new Window { Width = 1200, Height = 800, Content = lane, Title = "DocView private presentation measurement" };
            bool closed = false; window.Closed += (_, _) => closed = true;
            try
            {
                window.Show(); await UiMeasurements.NextCompositionAsync();
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                for (int repeat = 0; repeat < 20; repeat++)
                {
                    var before = lane.Presented(); int created = cache.Created, prepared = lane.Prepared;
                    PageFrame fresh = new(frames[0].PageCount, frames[0].Width, frames[0].Height, frames[0].Pixels, frames[0].DecodeMilliseconds);
                    double uiWorkMs = 0;
                    await journal.MeasureAsync("synthetic-1000-row-presentation", stable ? "wpf-stable-row-bitmap-lru" : "wpf-reset-collection-recreate-bitmaps", repeat, async () =>
                    {
                        long started = Stopwatch.GetTimestamp();
                        if (stable) rows[0].SetFrame(fresh);
                        else { rows = rows.Select((row, index) => new Row(index, index == 0 ? fresh : row.Frame)).ToArray(); lane.ItemsSource = rows; }
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        uiWorkMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        await UiMeasurements.NextCompositionAsync(); return null;
                    });
                    var after = lane.Presented();
                    int replaced = after.Count(pair => before.TryGetValue(pair.Key, out var old) && !ReferenceEquals(pair.Value, old));
                    if (after.Count != 5 || replaced != (stable ? 1 : 5) || !after.Values.OfType<BitmapSource>().All(b => b.IsFrozen)) throw new InvalidDataException();
                    journal.Evidence(new { Scenario = stable ? "stable-row-presenter" : "reset-presenter", Iteration = repeat,
                        RealizedRows = after.Count, MetadataRows = lane.Items.Count, ReplacedBitmaps = replaced,
                        NewBitmaps = cache.Created - created, ContainersPrepared = lane.Prepared - prepared,
                        LruAccountedBytes = cache.Bytes, LruEntries = cache.Count, LruHits = cache.Hits, FullPageCacheEnabled = false });
                    journal.Evidence(new { Scenario = stable ? "stable-row-ui-work" : "reset-ui-work", Iteration = repeat,
                        DispatcherMutationThroughContextIdleMs = uiWorkMs, CompositionWaitExcluded = true });
                }
            }
            finally { window.Close(); if (!closed) throw new InvalidOperationException(); lane.ItemsSource = null; cache.Clear(); }
        }
    }

    private sealed class Row(int index, PageFrame? frame) : INotifyPropertyChanged
    {
        internal int Index { get; } = index;
        internal PageFrame? Frame { get; private set; } = frame;
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void SetFrame(PageFrame next) { Frame = next; PropertyChanged?.Invoke(this, new(nameof(Frame))); }
    }

    /// <summary>O(1) recency; conservative accounting includes retained BGRA plus its native WPF bitmap copy.</summary>
    private sealed class BitmapLru
    {
        private readonly Dictionary<PageFrame, LinkedListNode<(PageFrame Frame, BitmapSource Bitmap)>> entries = new(ReferenceEqualityComparer.Instance);
        private readonly LinkedList<(PageFrame Frame, BitmapSource Bitmap)> order = new();
        internal int Created { get; private set; }
        internal int Hits { get; private set; }
        internal long Bytes { get; private set; }
        internal int Count => entries.Count;
        internal BitmapSource Get(PageFrame frame, bool reuse)
        {
            if (reuse && entries.TryGetValue(frame, out var node)) { Hits++; order.Remove(node); order.AddFirst(node); return node.Value.Bitmap; }
            var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4);
            bitmap.Freeze(); Created++;
            if (!reuse) return bitmap;
            long cost = checked(frame.Pixels.LongLength * 2);
            if (cost > 16L * 1024 * 1024) return bitmap;
            entries.Add(frame, order.AddFirst((frame, bitmap))); Bytes += cost;
            while (Bytes > 16L * 1024 * 1024 || entries.Count > 64)
            { var last = order.Last!; entries.Remove(last.Value.Frame); Bytes -= last.Value.Frame.Pixels.LongLength * 2; order.RemoveLast(); }
            return bitmap;
        }
        internal void Clear() { entries.Clear(); order.Clear(); Bytes = 0; }
    }

    private sealed class Lane(BitmapLru cache, bool reuse) : ListBox
    {
        private readonly HashSet<Container> realized = [];
        internal int Prepared { get; private set; }
        protected override DependencyObject GetContainerForItemOverride() => new Container(cache, reuse);
        protected override bool IsItemItsOwnContainerOverride(object item) => item is Container;
        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        { base.PrepareContainerForItemOverride(element, item); var row = (Container)element; row.Bind((Row)item); realized.Add(row); Prepared++; }
        protected override void ClearContainerForItemOverride(DependencyObject element, object item)
        { var row = (Container)element; row.Bind(null); realized.Remove(row); base.ClearContainerForItemOverride(element, item); }
        internal Dictionary<int, ImageSource?> Presented() => realized.Where(r => r.Item is not null && r.IsVisible).ToDictionary(r => r.Item!.Index, r => (ImageSource?)r.Image.Source);
        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e); VirtualizingPanel.SetIsVirtualizing(this, true); VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel); VirtualizingPanel.SetCacheLength(this, new VirtualizationCacheLength(0));
            ScrollViewer.SetCanContentScroll(this, true); ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        }
    }

    private sealed class Container(BitmapLru cache, bool reuse) : ListBoxItem
    {
        internal readonly Image Image = new() { Height = 105, Stretch = Stretch.Uniform };
        internal Row? Item { get; private set; }
        private PageFrame? displayed;
        protected override void OnInitialized(EventArgs e) { base.OnInitialized(e); Height = 140; Content = Image; }
        internal void Bind(Row? row)
        {
            if (Item is not null) Item.PropertyChanged -= Changed;
            Item = row; if (row is not null) row.PropertyChanged += Changed;
            displayed = null; Image.Source = null; Refresh();
        }
        private void Changed(object? sender, PropertyChangedEventArgs e) => Refresh();
        private void Refresh()
        {
            if (ReferenceEquals(Item?.Frame, displayed)) return;
            displayed = Item?.Frame; Image.Source = displayed is null ? null : cache.Get(displayed, reuse);
        }
    }
}
