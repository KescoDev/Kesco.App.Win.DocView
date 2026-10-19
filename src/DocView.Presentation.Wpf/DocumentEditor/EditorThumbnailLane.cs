using System.Collections.Immutable;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Панель страниц редактора с повторным использованием контейнеров, включая строки исключённых страниц только с метаданными для восстановления.</summary>
/// <remarks>The owning surface supplies demand to its single Core viewport coordinator. This View
/// starts no requests or queue: it reports only actually visible stable IDs, at most 128, without prefetch.
/// Each realized item borrows one guarded thumbnail and owns its bounded WPF image copy. Disposal
/// releases subscriptions/copies and aborts the one pending Dispatcher layout observation.</remarks>
internal sealed class EditorThumbnailLane : ListBox, IDisposable
{
    private readonly DocumentEditorViewModel editor;
    private readonly HashSet<PageItem> realized = [];
    private readonly ThumbnailBitmapCache57 bitmaps = new();
    private ImmutableArray<EditingPage> indexed = [];
    private readonly HashSet<Guid> selectedIds = [];
    private Dictionary<Guid, EditingPage> itemsById = [];
    private IReadOnlyList<EditingPageThumbnail>? boundThumbnails;
    private DocumentEditingAvailability? availability;
    private bool editorClosed;
    internal long ProjectionUpdates { get; private set; }
    private ScrollViewer? scroll;
    private DispatcherOperation? measure;
    private DispatcherOperation? reveal;
    private Guid? activePage;
    private bool updating, disposed;
    internal event EventHandler? ViewportChanged;

    internal EditorThumbnailLane(DocumentEditorViewModel editor)
    {
        this.editor = editor; ThumbnailVisuals.Apply(this);
        SelectionMode = SelectionMode.Extended;
        AutomationProperties.SetAutomationId(this, "Editor.Thumbnails");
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

    /// <summary>Только фактические строки видимой области; проверка доступа и правила пикселей исключённых страниц остаются в Core.</summary>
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
            // Неизменяемая идентичность графа определяется за O(1): отрисовка полных страниц и уведомления состояния команд
            // не должны обходить все страницы или перепривязывать каждую созданную миниатюру.
            bool graphChanged = indexed != pages;
            bool selectionChanged = !selectedIds.SetEquals(editor.SelectedPages);
            bool thumbnailsChanged = !ReferenceEquals(boundThumbnails, editor.VisibleThumbnails);
            bool accessChanged = availability != editor.State?.Availability || editorClosed != editor.IsClosed;
            var current = editor.ActivePage?.Id;
            if (!graphChanged && !selectionChanged && !thumbnailsChanged && !accessChanged && activePage == current) return;
            ProjectionUpdates++;
            bool reordered = graphChanged && (indexed.Length != pages.Length || !indexed.Select(page => page.Id).SequenceEqual(pages.Select(page => page.Id)));
            if (reordered)
            {
                ItemsSource = editor.Pages;
                itemsById = pages.ToDictionary(page => page.Id);
                ScheduleMeasure();
            }
            indexed = pages;
            boundThumbnails = editor.VisibleThumbnails;
            availability = editor.State?.Availability; editorClosed = editor.IsClosed;
            if (activePage != current || reordered) { activePage = current; ScheduleReveal(); }
            // SelectedItems сохраняет метаданные строк вне экрана; повторно используемые контейнеры не должны обрезать выбор.
            if (selectionChanged || reordered)
            {
                foreach (var page in SelectedItems.Cast<EditingPage>().ToArray())
                    if (!editor.SelectedPages.Contains(page.Id) || editor.FindPage(page.Id) is null) SelectedItems.Remove(page);
                var selected = SelectedItems.Cast<EditingPage>().Select(page => page.Id).ToHashSet();
                // ItemsSource сохраняет объекты при неизменном порядке; используем их идентичность для выбора WPF.
                foreach (var id in editor.SelectedPages)
                    if (!selected.Contains(id) && itemsById.TryGetValue(id, out var page)) SelectedItems.Add(page);
                selectedIds.Clear(); selectedIds.UnionWith(editor.SelectedPages);
            }
            var thumbnails = thumbnailsChanged || graphChanged || accessChanged
                ? editor.VisibleThumbnails.ToDictionary(row => row.Page) : null;
            foreach (var row in realized)
            {
                if (graphChanged)
                {
                    int index = ItemContainerGenerator.IndexFromContainer(row);
                    if (index >= 0 && index < pages.Length) row.SetPage(pages[index], index + 1);
                }
                if (thumbnails is not null) row.Bind(row.Page is { } page ? thumbnails.GetValueOrDefault(page.Id) : null);
                if (selectionChanged || reordered) row.IsSelected = row.Page is { } selectedPage && selectedIds.Contains(selectedPage.Id);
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
    { if (args.VerticalChange != 0 || args.ViewportHeightChange != 0 || args.ExtentHeightChange != 0 || args.ViewportWidthChange != 0) ScheduleMeasure(); }
    private void DetachScroll() { if (scroll is not null) scroll.ScrollChanged -= Scrolled; scroll = null; }

    /// <summary>Следует явной навигации страницы после компоновки, сохраняя ручную прокрутку при пассивных уведомлениях отрисовки.</summary>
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

    /// <summary>Объединяет события контейнеров, прокрутки и компоновки в одно конечное уведомление после компоновки без ввода-вывода.</summary>
    private void ScheduleMeasure()
    {
        if (disposed || !IsLoaded || measure is { Status: DispatcherOperationStatus.Pending }) return;
        measure = Dispatcher.InvokeAsync(() => { measure = null; if (!disposed) ViewportChanged?.Invoke(this, EventArgs.Empty); }, DispatcherPriority.Loaded);
    }
    protected override DependencyObject GetContainerForItemOverride() => new PageItem(bitmaps);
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

    /// <summary>Освобождает только визуальные копии и обработчики панели; заимствованный редактор не освобождает.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true; editor.PropertyChanged -= Changed;
        DetachScroll(); measure?.Abort(); measure = null; reveal?.Abort(); reveal = null;
        foreach (var row in realized) row.Bind(null); realized.Clear(); ItemsSource = null; bitmaps.Clear();
        itemsById.Clear(); selectedIds.Clear(); boundThumbnails = null; indexed = [];
    }

    private sealed class PageItem : ListBoxItem
    {
        private readonly ThumbnailBitmapCache57 bitmaps;
        private readonly Image image = new() { Width = ThumbnailVisuals.ImageSize, Height = ThumbnailVisuals.ImageSize, Margin = new Thickness(0, 0, 0, 8), Stretch = Stretch.Uniform };
        private readonly TextBlock caption = new() { HorizontalAlignment = HorizontalAlignment.Left };
        private EditingPageThumbnail? thumbnail;
        private PageFrame? displayed;
        private int pageNumber;
        internal EditingPage? Page { get; private set; }
        internal PageItem(ThumbnailBitmapCache57 bitmaps)
        {
            this.bitmaps = bitmaps;
            ThumbnailVisuals.ApplyTile(this);
            var panel = new StackPanel(); panel.Children.Add(image); panel.Children.Add(caption); Content = panel;
        }
        internal void SetPage(EditingPage page, int number)
        {
            if (ReferenceEquals(Page, page) && pageNumber == number) return;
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
            if (!ReferenceEquals(frame, displayed)) { displayed = frame; image.Source = frame is null ? null : bitmaps.Get(frame); }
            caption.Text = thumbnail is { } row ? (row.IsIncluded ? $"{row.PageNumber}" : $"{row.PageNumber} — исключена") : Page?.IsIncluded == false ? $"{pageNumber} — исключена" : $"{pageNumber}";
            ToolTip = thumbnail?.AccessibleDescription;
            string description = thumbnail?.AccessibleDescription ?? "Миниатюра не загружена";
            AutomationProperties.SetName(this, description); AutomationProperties.SetName(image, description);
        }
    }
}
