using System.Collections.Immutable;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Recycled editor page lane, including metadata-only excluded rows for restore.</summary>
/// <remarks>The owning surface supplies demand to its single Core viewport coordinator. This View
/// starts no requests or queue: it reports only actually visible stable IDs, at most 128, without prefetch.
/// Each realized item borrows one guarded thumbnail and owns its bounded WPF image copy. Disposal
/// releases subscriptions/copies and aborts the one pending Dispatcher layout observation.</remarks>
internal sealed class EditorThumbnailLane : ListBox, IDisposable
{
    private const double RowHeight = 140;
    private readonly DocumentEditorViewModel editor;
    private readonly HashSet<PageItem> realized = [];
    private ImmutableArray<EditingPage> indexed = [];
    private ScrollViewer? scroll;
    private DispatcherOperation? measure;
    private DispatcherOperation? reveal;
    private Guid? activePage;
    private bool updating, disposed;
    internal event EventHandler? ViewportChanged;

    internal EditorThumbnailLane(DocumentEditorViewModel editor)
    {
        this.editor = editor; Background = Brushes.AliceBlue; BorderBrush = SystemColors.ControlDarkBrush; BorderThickness = new Thickness(1);
        SelectionMode = SelectionMode.Extended;
        ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(ThumbnailTilePanel)));
        AutomationProperties.SetAutomationId(this, "Editor.Thumbnails");
        VirtualizingPanel.SetIsVirtualizing(this, true); VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel); VirtualizingPanel.SetCacheLength(this, new VirtualizationCacheLength(0));
        ScrollViewer.SetCanContentScroll(this, true); ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        Loaded += OnLoaded; Unloaded += OnUnloaded; SizeChanged += (_, _) => ScheduleMeasure();
        IsVisibleChanged += (_, _) => { ScheduleMeasure(); if (IsVisible) ScheduleReveal(); };
        SelectionChanged += (_, args) =>
        {
            if (disposed || updating) return;
            var selected = SelectedItems.Cast<EditingPage>().Select(page => page.Id).ToArray();
            editor.SetSelection(selected, (args.AddedItems.OfType<EditingPage>().LastOrDefault() ?? SelectedItem as EditingPage)?.Id);
        };
        editor.PropertyChanged += Changed; Update();
    }

    /// <summary>Actual viewport rows only; authorization and excluded-page pixel policy remain in Core.</summary>
    internal IReadOnlyList<Guid> VisiblePages()
    {
        if (disposed || !IsVisible || !IsLoaded || ActualHeight <= 0) return [];
        return realized.Where(row => row.IsVisible && row.ActualHeight > 0 && row.Page is not null)
            .Where(row => { double top = row.TranslatePoint(new Point(), this).Y; return top < ActualHeight && top + row.ActualHeight > 0; })
            .OrderBy(row => ItemContainerGenerator.IndexFromContainer(row)).Take(128).Select(row => row.Page!.Id).ToArray();
    }

    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        if (disposed) return;
        updating = true;
        try
        {
            var pages = editor.State?.Graph.Pages ?? ImmutableArray<EditingPage>.Empty;
            bool reordered = indexed.Length != pages.Length || !indexed.Select(page => page.Id).SequenceEqual(pages.Select(page => page.Id));
            if (reordered) { ItemsSource = editor.Pages; ScheduleMeasure(); }
            indexed = pages;
            var current = editor.ActivePage?.Id;
            if (activePage != current || reordered) { activePage = current; ScheduleReveal(); }
            // SelectedItems retains metadata for offscreen rows; recycled containers must not truncate selection.
            foreach (var page in SelectedItems.Cast<EditingPage>().ToArray())
                if (!editor.SelectedPages.Contains(page.Id) || editor.FindPage(page.Id) is null) SelectedItems.Remove(page);
            var selected = SelectedItems.Cast<EditingPage>().Select(page => page.Id).ToHashSet();
            foreach (var id in editor.SelectedPages)
                if (!selected.Contains(id) && Items.Cast<EditingPage>().FirstOrDefault(page => page.Id == id) is { } page) SelectedItems.Add(page);
            foreach (var row in realized)
            {
                int index = ItemContainerGenerator.IndexFromContainer(row);
                if (index >= 0 && index < pages.Length) row.SetPage(pages[index], index + 1);
                row.Bind(editor.VisibleThumbnails.FirstOrDefault(thumbnail => thumbnail.Page == row.Page?.Id));
                row.IsSelected = row.Page is { } page && editor.SelectedPages.Contains(page.Id);
            }
        }
        finally { updating = false; }
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        DetachScroll(); scroll = FindScroll(this); if (scroll is not null) scroll.ScrollChanged += Scrolled; ScheduleMeasure(); ScheduleReveal();
    }
    private void OnUnloaded(object sender, RoutedEventArgs args)
    { DetachScroll(); measure?.Abort(); measure = null; reveal?.Abort(); reveal = null; ViewportChanged?.Invoke(this, EventArgs.Empty); }
    private void Scrolled(object sender, ScrollChangedEventArgs args)
    { if (args.VerticalChange != 0 || args.ViewportHeightChange != 0 || args.ExtentHeightChange != 0) ScheduleMeasure(); }
    private void DetachScroll() { if (scroll is not null) scroll.ScrollChanged -= Scrolled; scroll = null; }

    /// <summary>Follows explicit page navigation after layout, preserving manual scroll during passive render notifications.</summary>
    /// <remarks>Legacy EnsureVisible semantics with one coalesced callback. WPF realizes the destination viewport;
    /// the common viewport queue subsequently loads only those rows, never every intermediate page.</remarks>
    private void ScheduleReveal()
    {
        if (disposed || !IsLoaded || !IsVisible || reveal is { Status: DispatcherOperationStatus.Pending }) return;
        reveal = Dispatcher.InvokeAsync(() =>
        {
            reveal = null;
            if (!disposed && IsLoaded && IsVisible && editor.ActivePage is { } current) ScrollIntoView(current);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Coalesces container/scroll/layout events into one finite post-layout notification, without IO.</summary>
    private void ScheduleMeasure()
    {
        if (disposed || !IsLoaded || measure is { Status: DispatcherOperationStatus.Pending }) return;
        measure = Dispatcher.InvokeAsync(() => { measure = null; if (!disposed) ViewportChanged?.Invoke(this, EventArgs.Empty); }, DispatcherPriority.Loaded);
    }
    protected override DependencyObject GetContainerForItemOverride() => new PageItem();
    protected override bool IsItemItsOwnContainerOverride(object item) => item is PageItem;
    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item); var row = (PageItem)element;
        row.SetPage((EditingPage)item, Items.IndexOf(item) + 1); realized.Add(row); bool wasUpdating = updating; updating = true;
        try { row.IsSelected = editor.SelectedPages.Contains(row.Page!.Id); row.Bind(editor.VisibleThumbnails.FirstOrDefault(x => x.Page == row.Page.Id)); }
        finally { updating = wasUpdating; }
        ScheduleMeasure();
    }
    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    { var row = (PageItem)element; row.Bind(null); realized.Remove(row); base.ClearContainerForItemOverride(element, item); ScheduleMeasure(); }
    private static ScrollViewer? FindScroll(DependencyObject node)
    {
        if (node is ScrollViewer viewer) return viewer;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FindScroll(VisualTreeHelper.GetChild(node, i)) is { } found) return found;
        return null;
    }

    /// <summary>Releases only this lane's visual copies/listeners; it never disposes the borrowed editor.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true; editor.PropertyChanged -= Changed;
        DetachScroll(); measure?.Abort(); measure = null; reveal?.Abort(); reveal = null;
        foreach (var row in realized) row.Bind(null); realized.Clear(); ItemsSource = null;
    }

    private sealed class PageItem : ListBoxItem
    {
        private readonly Image image = new() { Height = 105, Stretch = Stretch.Uniform };
        private readonly TextBlock caption = new() { HorizontalAlignment = HorizontalAlignment.Center };
        private EditingPageThumbnail? thumbnail;
        private PageFrame? displayed;
        private int pageNumber;
        internal EditingPage? Page { get; private set; }
        internal PageItem()
        {
            Height = RowHeight; Padding = new Thickness(3); HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var panel = new StackPanel(); panel.Children.Add(image); panel.Children.Add(caption); Content = panel;
        }
        internal void SetPage(EditingPage page, int number)
        {
            Page = page; pageNumber = number; Opacity = page.IsIncluded ? 1 : .5;
            AutomationProperties.SetAutomationId(this, "Editor.Thumbnail." + page.Id.ToString("N"));
        }
        internal void Bind(EditingPageThumbnail? row)
        {
            if (!ReferenceEquals(row, thumbnail))
            {
                if (thumbnail is not null) thumbnail.PropertyChanged -= Changed;
                thumbnail = row; if (thumbnail is not null) thumbnail.PropertyChanged += Changed;
            }
            Refresh();
        }
        private void Changed(object? sender, PropertyChangedEventArgs args) => Refresh();
        private void Refresh()
        {
            var frame = thumbnail?.Frame;
            if (!ReferenceEquals(frame, displayed)) { displayed = frame; image.Source = frame is null ? null : EditorFrameImage.Create(frame); }
            caption.Text = thumbnail is { } row ? (row.IsIncluded ? $"{row.PageNumber}" : $"{row.PageNumber} — исключена") : Page?.IsIncluded == false ? $"{pageNumber} — исключена" : $"{pageNumber}";
            ToolTip = thumbnail?.AccessibleDescription;
            string description = thumbnail?.AccessibleDescription ?? "Миниатюра не загружена";
            AutomationProperties.SetName(this, description); AutomationProperties.SetName(image, description);
        }
    }
}
