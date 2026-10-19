using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace DocView.Presentation.Wpf;

/// <summary>Объединяет события видимой области в ограниченные чтения следующей страницы. Ошибка и отсутствие продвижения требуют явного повтора.</summary>
internal sealed class IncrementalGrid59 : IDisposable
{
    private readonly Control grid;
    private readonly Func<bool> canRead;
    private readonly Func<int> count;
    private readonly Func<Task> read;
    private readonly Action<Exception> failed;
    private bool scheduled, running, stopped, disposed, draggingScrollBar;
    private int remaining = 8;
    private object? source;

    internal IncrementalGrid59(Control grid, Func<bool> canRead, Func<int> count, Func<Task> read, Action<Exception> failed)
    {
        this.grid = grid; this.canRead = canRead; this.count = count; this.read = read; this.failed = failed;
        grid.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Scrolled));
        grid.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(DragStarted), true);
        grid.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(DragCompleted), true);
        grid.Loaded += Loaded; grid.Unloaded += Unloaded; grid.SizeChanged += Resized;
    }
    internal void Update(object? sourceIdentity)
    {
        if (!Equals(source, sourceIdentity)) { source = sourceIdentity; stopped = false; remaining = 8; }
        Schedule();
    }
    internal void Retry() { stopped = false; remaining = 8; Schedule(); }
    private bool OwnVerticalScrollBar(object source)
    {
        for (DependencyObject? node = source as DependencyObject; node is not null && node != grid; node = VisualTreeHelper.GetParent(node))
            if (node is ScrollBar bar) return bar.Orientation == Orientation.Vertical && ReferenceEquals(bar.TemplatedParent, Viewer(grid));
        return false;
    }
    private void DragStarted(object sender, DragStartedEventArgs args)
    { if (OwnVerticalScrollBar(args.OriginalSource)) draggingScrollBar = true; }
    private void DragCompleted(object sender, DragCompletedEventArgs args)
    {
        if (!OwnVerticalScrollBar(args.OriginalSource)) return;
        draggingScrollBar = false; remaining = 8; Schedule();
    }
    private void Loaded(object sender, RoutedEventArgs args) => Schedule();
    private void Unloaded(object sender, RoutedEventArgs args) => draggingScrollBar = false;
    private void Resized(object sender, SizeChangedEventArgs args) { remaining = 8; Schedule(); }
    private void Scrolled(object sender, ScrollChangedEventArgs args)
    {
        if (args.OriginalSource is not ScrollViewer viewer || !ReferenceEquals(viewer, Viewer(grid))) return;
        if (args.VerticalChange != 0) remaining = 8;
        Schedule();
    }
    private void Schedule()
    {
        // Добавление при удерживаемом ползунке меняет его диапазон и размер под указателем. Сохраняем устойчивость перетаскивания
        // по уже загруженным строкам; допускаем следующую страницу только после определения окончательного смещения.
        if (disposed || stopped || running || scheduled || draggingScrollBar || remaining == 0 || !grid.IsLoaded || !canRead()) return;
        scheduled = true;
        grid.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            scheduled = false;
            if (disposed || stopped || running || draggingScrollBar || remaining == 0 || !canRead() || Viewer(grid) is not { } scroll ||
                scroll.ViewportHeight <= 0 || scroll.VerticalOffset + scroll.ViewportHeight < scroll.ExtentHeight - 2) return;
            running = true; remaining--; int before = count(); object? owner = source;
            try { await read(); if (Equals(owner, source) && count() <= before) stopped = true; }
            catch (OperationCanceledException) { if (Equals(owner, source)) stopped = true; }
            catch (Exception error) { if (Equals(owner, source)) { stopped = true; failed(error); } }
            finally { running = false; Schedule(); }
        }));
    }
    private static ScrollViewer? Viewer(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ScrollViewer viewer) return viewer;
            if (Viewer(child) is { } found) return found;
        }
        return null;
    }
    public void Dispose()
    {
        disposed = true;
        grid.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Scrolled));
        grid.RemoveHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(DragStarted));
        grid.RemoveHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(DragCompleted));
        grid.Loaded -= Loaded; grid.Unloaded -= Unloaded; grid.SizeChanged -= Resized;
    }
}

/// <summary>Добавляет существующие объекты строк без сброса ItemsSource, выбранных контейнеров и смещения прокрутки.</summary>
internal sealed class IncrementalRows59<T> where T : class
{
    internal ObservableCollection<T> Items { get; } = [];
    internal void Set(IReadOnlyList<T> next)
    {
        bool append = next.Count >= Items.Count;
        for (int i = 0; append && i < Items.Count; i++) append = ReferenceEquals(Items[i], next[i]);
        if (!append) Items.Clear();
        for (int i = Items.Count; i < next.Count; i++) Items.Add(next[i]);
    }
}
