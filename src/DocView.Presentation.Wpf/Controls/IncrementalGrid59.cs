using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DocView.Presentation.Wpf;

/// <summary>Coalesces viewport events into bounded next-page reads. Failed/no-progress reads need explicit retry.</summary>
internal sealed class IncrementalGrid59 : IDisposable
{
    private readonly Control grid;
    private readonly Func<bool> canRead;
    private readonly Func<int> count;
    private readonly Func<Task> read;
    private readonly Action<Exception> failed;
    private bool scheduled, running, stopped, disposed;
    private int remaining = 8;
    private object? source;

    internal IncrementalGrid59(Control grid, Func<bool> canRead, Func<int> count, Func<Task> read, Action<Exception> failed)
    {
        this.grid = grid; this.canRead = canRead; this.count = count; this.read = read; this.failed = failed;
        grid.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Scrolled));
        grid.Loaded += Loaded; grid.SizeChanged += Resized;
    }
    internal void Update(object? sourceIdentity)
    {
        if (!Equals(source, sourceIdentity)) { source = sourceIdentity; stopped = false; remaining = 8; }
        Schedule();
    }
    internal void Retry() { stopped = false; remaining = 8; Schedule(); }
    private void Loaded(object sender, RoutedEventArgs args) => Schedule();
    private void Resized(object sender, SizeChangedEventArgs args) { remaining = 8; Schedule(); }
    private void Scrolled(object sender, ScrollChangedEventArgs args)
    {
        if (args.OriginalSource is not ScrollViewer viewer || !ReferenceEquals(viewer, Viewer(grid))) return;
        if (args.VerticalChange != 0) remaining = 8;
        Schedule();
    }
    private void Schedule()
    {
        if (disposed || stopped || running || scheduled || remaining == 0 || !grid.IsLoaded || !canRead()) return;
        scheduled = true;
        grid.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            scheduled = false;
            if (disposed || stopped || running || remaining == 0 || !canRead() || Viewer(grid) is not { } scroll ||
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
        grid.Loaded -= Loaded; grid.SizeChanged -= Resized;
    }
}

/// <summary>Appends existing row objects without resetting ItemsSource, selected containers or scroll offset.</summary>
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
