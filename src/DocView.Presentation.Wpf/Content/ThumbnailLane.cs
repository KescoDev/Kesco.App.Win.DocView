using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Recycled page-index lane; only viewport pages obtain thumbnail models, decoded frames and WPF image sources.</summary>
/// <remarks>Document surface owns this adapter. Indexed IList stores only a page count; it never allocates an array
/// of all document pages. Fixed-height recycled containers permit pixel viewport calculation. One capacity-one
/// queue coalesces scrolling; visible count is capped at 128, prefetch at two, requests canceled on replacement/close.
/// Core owns authorization/cache/decoding; this View only translates scroll geometry and renders borrowed frames.
/// At most 128 visible WPF thumbnail copies are requested (240x320, about 38 MiB in addition to Core's 16 MiB LRU).
/// Close detaches bindings/subscriptions and drains the consumer before its borrowed preview is disposed.</remarks>
internal sealed class ThumbnailLane : Grid, IAsyncDisposable
{
    private readonly PreviewViewModel preview;
    private readonly ILogger logger;
    private readonly PageList pages;
    private readonly ThumbnailBitmapCache57 bitmaps = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3) };
    private readonly Channel<ViewportRequest> changes = Channel.CreateBounded<ViewportRequest>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private ViewportThumbnailViewModel? controller;
    private CancellationTokenSource? request;
    private ViewportRequest? wanted;
    private int count;
    private long generation;
    private bool closed;
    // Programmatic selection follows the current intent, independently of retained previous-page pixels.
    private bool synchronizingSelection;
    private Task? disposal;
    private DispatcherOperation? layout;
    private long resizeSuppressed;
    private Guid resizeOperation;
    private string viewportCause = "Selection";
    internal void ResizeStateChanged(bool deferred)
    {
        if (closed) return;
        if (deferred) { resizeOperation = ImageResizeGesture.Operation(this); resizeSuppressed = 0; layout?.Abort(); layout = null; }
        else
        {
            try { logger.LogDebug("Thumbnail resize released {ParentId}: suppressed {SuppressedCount}, generation {Generation}", resizeOperation, resizeSuppressed, generation); } catch { }
            ScheduleViewport("ResizeRelease");
        }
    }

    internal ThumbnailLane(PreviewViewModel preview, ILogger logger)
    {
        this.preview = preview; this.logger = logger;
        RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); RowDefinitions.Add(new() { Height = GridLength.Auto });
        pages = new PageList(() => { BindRows(); ScheduleViewport(); }, bitmaps) { SelectionMode = SelectionMode.Single };
        ThumbnailVisuals.Apply(pages);
        AutomationProperties.SetAutomationId(pages, "Preview.Thumbnails");
        Children.Add(pages); SetRow(status, 1); Children.Add(status); AutomationProperties.SetAutomationId(status, "Preview.ThumbnailStatus");
        pages.SelectionChanged += async (_, _) =>
        {
            if (closed || synchronizingSelection || pages.SelectedItem is not int page) return;
            try { await preview.GoToPageAsync((page + 1).ToString(CultureInfo.InvariantCulture)); }
            catch (Exception error) { logger.LogWarning("Thumbnail page action failed: {ExceptionType}", error.GetType().Name); }
        };
        pages.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Scrolled), true);
        Loaded += (_, _) => ScheduleViewport("Loaded");
        SizeChanged += (_, _) => ScheduleViewport("Resize"); IsVisibleChanged += (_, _) => ScheduleViewport("Visibility");
        consumer = ConsumeAsync();
    }
    /// <summary>Changes only this main-window lane's colors/font; the fixed virtualized tile geometry remains intact.</summary>
    internal void ApplyExperimentalAppearance()
    {
        ExperimentalVisualTheme.StyleSurface(pages);
        pages.FontFamily = new FontFamily("Segoe UI"); pages.FontSize = 12;
    }
    /// <summary>Adopts the currently borrowed controller and metadata count without fetching or decoding offscreen pages.</summary>
    internal void Update()
    {
        if (closed) return;
        if (!ReferenceEquals(controller, preview.Thumbnails))
        {
            // A document replacement is independent of the geometry gesture; never
            // attribute its fresh demand to the previous document's resize.
            resizeOperation = Guid.Empty;
            request?.Cancel(); generation++;
            if (controller is not null) controller.PropertyChanged -= Changed;
            bitmaps.Clear(); controller = preview.Thumbnails; if (controller is not null) controller.PropertyChanged += Changed; wanted = null; BindRows();
        }
        int next = preview.IsContentBusy ? 0 : preview.SelectedImage?.Pages ?? 0;
        if (next == 0 && preview.SelectedImage is not null) next = preview.Frame?.PageCount ?? 0;
        if (next != count) { count = next; pages.ItemsSource = new PageIndices(count); wanted = null; }
        SynchronizeCurrentPage();
        status.Text = controller?.Error ?? ""; viewportCause = "SelectionOrContentUpdate"; QueueViewport();
    }

    /// <summary>Follows successful toolbar/page-number navigation and document replacement in the lazy thumbnail lane.</summary>
    /// <remarks>Selection follows the latest page intent independently of a retained previous frame. The indexed item source and virtualized ScrollIntoView
    /// realize the target viewport, not all intervening pages. Ordinary thumbnail scrolling remains independent
    /// while the selected page is unchanged; the guarded event cannot feed back into a second preview request.</remarks>
    private void SynchronizeCurrentPage()
    {
        int target = preview.NavigationPageIndex;
        if (!preview.HasImageContext || target < 0 || target >= count ||
            pages.SelectedItem is int selected && selected == target) return;
        synchronizingSelection = true;
        try
        {
            pages.SelectedItem = target;
            pages.ScrollIntoView(target);
        }
        finally { synchronizingSelection = false; }
    }
    private void Scrolled(object sender, ScrollChangedEventArgs args)
    { if (args.VerticalChange != 0 || args.ViewportHeightChange != 0 || args.ExtentHeightChange != 0 || args.ViewportWidthChange != 0) ScheduleViewport(args.VerticalChange != 0 ? "Scroll" : "LayoutGeometry"); }
    private void ScheduleViewport(string cause = "ContainerLayout")
    {
        viewportCause = cause;
        if (ImageResizeGesture.IsDeferred(this)) { resizeSuppressed++; return; }
        if (closed || layout is { Status: DispatcherOperationStatus.Pending }) return;
        layout = Dispatcher.InvokeAsync(() => { layout = null; QueueViewport(); }, DispatcherPriority.Loaded);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        // The current controller is invoked on this Dispatcher; detach before its off-context resource teardown.
        Dispatcher.VerifyAccess(); if (closed) return;
        if (args.PropertyName == nameof(ViewportThumbnailViewModel.Visible)) BindRows();
        status.Text = controller?.Error ?? "";
    }
    private void BindRows()
    {
        if (closed) return;
        foreach (var row in pages.Realized) row.Bind(controller?.Visible.FirstOrDefault(x => x.PageIndex == row.Index));
    }
    /// <summary>Captures fixed-row visible geometry; duplicate layouts do not restart the same Core generation.</summary>
    private void QueueViewport()
    {
        if (closed) return;
        // Context replacement still cancels obsolete work through Update; geometry itself waits for release.
        if (preview.IsDetailPending) { if (request is not null) { request.Cancel(); wanted = null; } return; }
        if (ImageResizeGesture.IsDeferred(this)) { resizeSuppressed++; return; }
        var origin = resizeOperation; resizeOperation = Guid.Empty;
        var visible = IsVisible && IsLoaded ? pages.Realized.Where(row => row.ActualHeight > 0 && row.IsVisible)
            .Where(row => { double top = row.TranslatePoint(new Point(), pages).Y; return top < pages.ActualHeight && top + row.ActualHeight > 0; })
            .OrderBy(row => row.Index).Take(128).Select(row => row.Index).ToArray() : [];
        var image = preview.IsContentBusy ? null : preview.SelectedImage; var scope = preview.ContentContext; int rotation = preview.QuarterTurns;
        if (wanted is { } previous && previous.Image == image && previous.Context == scope && previous.Rotation == rotation && previous.Pages.SequenceEqual(visible)) return;
        if (wanted is { } old && (old.Image != image || old.Context != scope || old.Rotation != rotation)) request?.Cancel();
        wanted = new(scope, image, rotation, visible, ++generation, origin); changes.Writer.TryWrite(wanted);
        logger.LogDebug("Thumbnail viewport queued: generation {Generation}, image {ImageId}, visible {VisibleCount}, pages {VisiblePages}, viewport {ViewportWidth}x{ViewportHeight}, status height {StatusHeight}, status error {HasError}, cause {ViewportCause}",
            generation, image?.ImageId, visible.Length, string.Join(',', visible), pages.ActualWidth, pages.ActualHeight, status.ActualHeight, !string.IsNullOrEmpty(controller?.Error), viewportCause);
    }
    private async Task ConsumeAsync()
    {
        Task previous = Task.CompletedTask;
        try
        {
            await foreach (var viewport in changes.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                // Update the desired set while a retained page is loading; Core completes the superseded demand.
                Task next = await Dispatcher.InvokeAsync(() => ApplyViewportAsync(viewport));
                await previous.ConfigureAwait(false); previous = next;
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally { await previous.ConfigureAwait(false); }
    }
    private async Task ApplyViewportAsync(ViewportRequest viewport)
    {
        if (closed || viewport.Generation != generation || viewport.Image != preview.SelectedImage) return;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); request = source;
        using var correlation = viewport.ResizeOperation == Guid.Empty ? null : logger.BeginScope(new Dictionary<string, object> { ["ParentId"] = viewport.ResizeOperation, ["Action"] = "ResizeThumbnailCommit" });
        try
        {
            if (viewport.Image is null || viewport.Context is null) return;
            int[] ahead = viewport.Pages.Length == 0 ? [] : Enumerable.Range(viewport.Pages[^1] + 1, Math.Min(2, Math.Max(0, count - viewport.Pages[^1] - 1))).ToArray();
            await preview.LoadThumbnailsAsync(viewport.Pages, ahead, source.Token);
            logger.LogDebug("Thumbnail viewport completed: generation {Generation}, frames {FrameCount}", viewport.Generation, controller?.Visible.Count(x => x.Frame is not null) ?? 0);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception error) { logger.LogWarning("Thumbnail viewport failed: {ExceptionType}", error.GetType().Name); status.Text = "Не удалось загрузить миниатюры."; }
        finally { if (ReferenceEquals(request, source)) request = null; }
    }
    public ValueTask DisposeAsync()
    {
        Dispatcher.VerifyAccess(); if (disposal is not null) return new(disposal);
        closed = true; request?.Cancel(); layout?.Abort();
        pages.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Scrolled));
        if (controller is not null) controller.PropertyChanged -= Changed;
        foreach (var row in pages.Realized) row.Bind(null); pages.ItemsSource = null; changes.Writer.TryComplete();
        bitmaps.Clear();
        return new(disposal = CloseAsync());
    }
    private async Task CloseAsync() { await lifetime.CancelAsync(); try { await consumer; } finally { lifetime.Dispose(); } }
    private sealed record ViewportRequest(DocumentReadContext? Context, DocumentImageMetadata? Image, int Rotation, int[] Pages, long Generation, Guid ResizeOperation);

    /// <summary>Read-only random-access count adapter used by WPF's collection view; enumerator is only a compatibility fallback.</summary>
    private sealed class PageIndices(int count) : IList
    {
        public int Count => count; public bool IsReadOnly => true; public bool IsFixedSize => true; public bool IsSynchronized => false; public object SyncRoot => this;
        public object? this[int index] { get => index >= 0 && index < count ? index : throw new ArgumentOutOfRangeException(nameof(index)); set => throw new NotSupportedException(); }
        public bool Contains(object? value) => value is int index && index >= 0 && index < count;
        public int IndexOf(object? value) => Contains(value) ? (int)value! : -1;
        public IEnumerator GetEnumerator() { for (int i = 0; i < count; i++) yield return i; }
        public void CopyTo(Array array, int index) { for (int i = 0; i < count; i++) array.SetValue(i, index + i); }
        public int Add(object? value) => throw new NotSupportedException(); public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException(); public void Remove(object? value) => throw new NotSupportedException(); public void RemoveAt(int index) => throw new NotSupportedException();
    }
    /// <summary>Owns only realized/recycled containers; the callback binds small current-viewport state.</summary>
    private sealed class PageList(Action prepared, ThumbnailBitmapCache57 bitmaps) : ListBox
    {
        internal HashSet<PageItem> Realized { get; } = [];
        protected override DependencyObject GetContainerForItemOverride() => new PageItem(bitmaps);
        protected override bool IsItemItsOwnContainerOverride(object item) => item is PageItem;
        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        { base.PrepareContainerForItemOverride(element, item); var row = (PageItem)element; row.SetIndex((int)item); Realized.Add(row); prepared(); }
        protected override void ClearContainerForItemOverride(DependencyObject element, object item)
        { var row = (PageItem)element; row.Bind(null); Realized.Remove(row); base.ClearContainerForItemOverride(element, item); }
    }
    private sealed class PageItem : ListBoxItem
    {
        private readonly Image image = new() { Width = ThumbnailVisuals.ImageSize, Height = ThumbnailVisuals.ImageSize, Margin = new Thickness(0, 0, 0, 8), Stretch = Stretch.Uniform };
        private readonly TextBlock label = new() { HorizontalAlignment = HorizontalAlignment.Left };
        private readonly StackPanel panel = new();
        internal int Index { get; private set; }
        internal PageItem(ThumbnailBitmapCache57 bitmaps)
        {
            ThumbnailVisuals.ApplyTile(this);
            panel.Children.Add(image); panel.Children.Add(label); Content = panel;
            image.SetBinding(Image.SourceProperty, new Binding(nameof(PageThumbnail.Frame)) { Converter = new FrameConverter(bitmaps) });
            image.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(PageThumbnail.AccessibleDescription)));
        }
        internal void SetIndex(int index) { Index = index; Content = panel; label.Text = (index + 1).ToString(CultureInfo.InvariantCulture); AutomationProperties.SetAutomationId(this, $"Preview.Thumbnail.{index + 1}"); AutomationProperties.SetAutomationId(image, $"Preview.ThumbnailImage.{index + 1}"); }
        // ItemsControl owns the container's integer page-index DataContext during recycling.
        // Bind the visual panel explicitly so its image observes the portable thumbnail state.
        internal void Bind(PageThumbnail? row) { if (!ReferenceEquals(panel.DataContext, row)) panel.DataContext = row; }
    }
    private sealed class FrameConverter(ThumbnailBitmapCache57 bitmaps) : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not PageFrame frame) return null;
            return bitmaps.Get(frame);
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
