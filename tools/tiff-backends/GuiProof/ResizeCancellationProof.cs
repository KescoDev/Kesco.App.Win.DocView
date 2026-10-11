using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal static class ResizeCancellationProof
{
    internal static readonly List<object> Receipts = [];
    // Routed mouse events drive the real Thumb and GridSplitter class handlers,
    // including native resize data/adorner. This does not inject physical input.
    internal static async Task SurfaceAsync(Window window, FrameworkElement surface, ColumnDefinition column,
        List<string> checks, string name, Func<object?> selection, Func<(long Generation, object? Frame)> rendering)
    {
        // Flush the preceding explicit zoom/render before recording cancellation anchors.
        await Layout(window);
        var viewport = surface.GetType().GetField("viewport", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(surface)
            as DocView.Presentation.Core.EditorViewportLoadCoordinator;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (viewport?.IsWorking == true)
        { if (DateTime.UtcNow > deadline) throw new TimeoutException("R44InitialViewportNotSettled"); await Task.Delay(30); }
        await Layout(window);
        var splitter = (GridSplitter)surface.GetType().GetField("thumbnailSplitter", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
        var selected = selection();
        var scrolls = ThumbnailPresentationProof.Descendants(surface).OfType<ScrollViewer>().ToArray();
        var anchors = scrolls.Select(scroll => (scroll.HorizontalOffset, scroll.VerticalOffset)).ToArray();
        var original = column.Width;
        var beforeRendering = rendering();
        int commits = 0, cancels = 0;
        DragCompletedEventHandler completed = (_, args) => { if (args.Canceled) cancels++; else commits++; };
        splitter.DragCompleted += completed;
        try
        {
            Begin(splitter); Delta(splitter, 60); Assert(column.Width == original && Deferred(surface), name + "HeldGeometry");
            Escape(splitter); Release(splitter); await Layout(window);
            AssertCancelled("EscapeRelease");
            Assert(Equals(selected, selection()), name + "SelectionChangedOnCancel");
            var afterRendering = rendering();
            Assert(beforeRendering.Generation == afterRendering.Generation && ReferenceEquals(beforeRendering.Frame, afterRendering.Frame), name + "CancelTriggeredRender");
            for (int i = 0; i < scrolls.Length; i++)
                Assert(Math.Abs(scrolls[i].HorizontalOffset - anchors[i].HorizontalOffset) < .01 &&
                    Math.Abs(scrolls[i].VerticalOffset - anchors[i].VerticalOffset) < .01,
                    $"{name}ScrollAnchorChangedOnCancel:{i}:{anchors[i]}->{scrolls[i].HorizontalOffset},{scrolls[i].VerticalOffset}");
            checks.Add(name + "ActualWpfEscapeThenReleasePreservesGeometrySelectionAnchors");
            checks.Add(name + "ActualWpfCancelRetainsDetailGenerationAndFullPageFrame");

            Begin(splitter); Delta(splitter, 40); Release(splitter); await Layout(window);
            Assert(column.Width != original && commits == 1 && !Deferred(surface), name + "NextDragNotCommitted");
            checks.Add(name + "ActualWpfNextNormalReleaseCommits");
            column.Width = original; await Layout(window);

            Begin(splitter); Delta(splitter, 60); Mouse.Capture(null); await Layout(window);
            AssertCancelled("LostCapture"); checks.Add(name + "ActualWpfLostCaptureCancels");

            Begin(splitter); Delta(splitter, 60);
            var other = ThumbnailPresentationProof.Descendants((DependencyObject)window.Content).OfType<Button>().First(button => button.IsEnabled && button.IsVisible);
            other.Focus(); Escape(other); Release(splitter); await Layout(window);
            AssertCancelled("FocusElsewhere"); checks.Add(name + "ActualWpfEscapeWithFocusElsewhereCancels");

            Begin(splitter); Delta(splitter, 60);
            var content = window.Content; window.Content = null; await Layout(window);
            AssertCancelled("Unloaded");
            window.Content = content; await Layout(window);
            checks.Add(name + "ActualWpfUnloadHeldGestureCancels");
            Assert(cancels >= 4, name + "CancelOutcomeMissing");
        }
        finally
        {
            splitter.GetType().GetMethod("CancelActiveResize", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(splitter, null);
            splitter.DragCompleted -= completed;
        }
        void AssertCancelled(string phase)
        {
            Receipts.Add(new { Surface = name, Phase = phase, Before = original.Value, After = column.Width.Value,
                splitter.IsDragging, Deferred = Deferred(surface), Commits = commits, Cancels = cancels,
                SelectionPreserved = Equals(selected, selection()), PhysicalInput = false });
            Assert(column.Width == original && !splitter.IsDragging && !Deferred(surface) &&
                commits == 1 - (phase == "EscapeRelease" ? 1 : 0), name + phase + "AppliedPreviewOrRetainedDeferral");
        }
    }

    internal static async Task LifecycleAsync(List<string> checks)
    {
        var assembly = typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(150) });
        grid.ColumnDefinitions.Add(new() { Width = new(5) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var type = assembly.GetType("DocView.Presentation.Wpf.CancelablePreviewGridSplitter", true)!;
        var splitter = (GridSplitter)Activator.CreateInstance(type, true)!;
        splitter.ShowsPreview = true; splitter.Width = 5; splitter.ResizeDirection = GridResizeDirection.Columns;
        splitter.ResizeBehavior = GridResizeBehavior.PreviousAndNext; Grid.SetColumn(splitter, 1); grid.Children.Add(splitter);
        var gesture = assembly.GetType("DocView.Presentation.Wpf.ImageResizeGesture", true)!;
        var logger = new GestureLogger();
        gesture.GetMethod("Track", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [splitter, grid, logger, "R44CloseProof"]);
        var window = new Window { Width = 650, Height = 300, ShowActivated = false, Content = grid };
        try
        {
            window.Show(); await Layout(window);
            var plain = new GridSplitter { Width = 5, ShowsPreview = true, ResizeDirection = GridResizeDirection.Columns,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext };
            grid.Children.Clear(); Grid.SetColumn(plain, 1); grid.Children.Add(plain); await Layout(window);
            double baseline = grid.ColumnDefinitions[0].Width.Value;
            Begin(plain); Delta(plain, 60); plain.CancelDrag(); await Layout(window);
            Assert(grid.ColumnDefinitions[0].Width.Value != baseline, "NativeGridSplitterCounterexampleDidNotReproduce");
            Receipts.Add(new { Surface = "UnadaptedStandardGridSplitter", Phase = "NegativeControlCancelDrag",
                Before = baseline, After = grid.ColumnDefinitions[0].Width.Value, PhysicalInput = false });
            checks.Add("ActualWpfUnadaptedGridSplitterCancelDragReproducesPreviewCommit");
            grid.Children.Clear(); grid.ColumnDefinitions[0].Width = new(baseline); grid.Children.Add(splitter); await Layout(window);
            var original = grid.ColumnDefinitions[0].Width;
            Begin(splitter); Delta(splitter, 60); window.Close(); await Layout(window);
            Assert(grid.ColumnDefinitions[0].Width == original && !splitter.IsDragging && !Deferred(grid), "ActualWpfCloseAppliedPreview");
            checks.Add("ActualWpfClosingHeldStandardSplitterCancels");
            Assert(logger.Outcomes.SequenceEqual(new[] { "Begin", "Cancel" }), "DuplicateOrWrongCancelTelemetry");
            checks.Add("ActualWpfCancelTelemetryOneOutcomePerGesture");
        }
        finally { window.Close(); window.Content = null; }
        int committed = 0;
        var customType = assembly.GetType("DocView.Presentation.Wpf.WorkspacePanelSplitter", true)!;
        var custom = (Thumb)Activator.CreateInstance(customType, BindingFlags.Instance | BindingFlags.NonPublic, null,
            [grid, true, 0, 2, "R44CustomProof", (Action)(() => committed++), NullLogger.Instance], null)!;
        grid.Children.Clear(); Grid.SetColumn(custom, 1); grid.Children.Add(custom);
        var customWindow = new Window { Width = 650, Height = 300, ShowActivated = false, Content = grid };
        try
        {
            customWindow.Show(); await Layout(customWindow); var original = grid.ColumnDefinitions[0].Width;
            Begin(custom); Escape(custom); Release(custom); await Layout(customWindow);
            Assert(grid.ColumnDefinitions[0].Width == original && !custom.IsDragging && !Deferred(grid) && committed == 0, "CustomSplitterCancelContractChanged");
            SendKey(custom, Key.Right); await Layout(customWindow);
            Assert(committed == 1 && grid.ColumnDefinitions[0].Width != original, "CustomSplitterKeyboardAfterCancelChanged");
            checks.Add("ActualWpfCustomThumbCancelAndFollowingKeyboardContractPreserved");
        }
        finally { customWindow.Close(); }
    }
    private static bool Deferred(DependencyObject owner)
        => (bool)typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly.GetType("DocView.Presentation.Wpf.ImageResizeGesture", true)!
            .GetMethod("IsDeferred", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [owner])!;
    private static void Begin(Thumb thumb)
    {
        thumb.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Assert(thumb.IsDragging && ReferenceEquals(Mouse.Captured, thumb), "ActualWpfThumbDidNotStartOwnedCapture");
    }
    private static void Delta(Thumb thumb, double delta) => thumb.RaiseEvent(new DragDeltaEventArgs(delta, 0));
    private static void Release(Thumb thumb) => thumb.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
    private static void Escape(UIElement target) => SendKey(target, Key.Escape);
    private static void SendKey(UIElement target, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(args);
        if (!args.Handled) { args.RoutedEvent = Keyboard.KeyDownEvent; target.RaiseEvent(args); }
    }
    private static async Task Layout(Window window)
    { await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Loaded); await Task.Delay(120); }
    private static void Assert(bool condition, string failure) { if (!condition) throw new InvalidOperationException(failure); }
    private sealed class GestureLogger : ILogger
    {
        internal readonly List<string> Outcomes = [];
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
        {
            if (state is IEnumerable<KeyValuePair<string, object?>> values &&
                values.FirstOrDefault(value => value.Key == "Outcome").Value is string outcome) Outcomes.Add(outcome);
        }
    }
}
