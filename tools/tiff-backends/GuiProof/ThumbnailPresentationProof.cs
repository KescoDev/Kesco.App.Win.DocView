using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

internal static class ThumbnailPresentationProof
{
    internal static async Task CheckAsync(Window window, PreviewViewModel preview, string root, List<string> checks, CancellationToken token)
    {
        var assembly = typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly;
        var type = assembly.GetType("DocView.Presentation.Wpf.DocumentContentSurface", true)!;
        foreach (bool main in new[] { true, false })
        {
            var surface = (FrameworkElement)type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
                .Invoke([preview, NullLogger.Instance, null, null, null, main, null, null, null, null, main]);
            var band = (FrameworkElement?)type.GetProperty("HostCommandBand", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface);
            var parent = new DockPanel { Background = SystemColors.ControlBrush };
            if (band is not null) { DockPanel.SetDock(band, Dock.Top); parent.Children.Add(band); }
            parent.Children.Add(surface); window.Width = 1050; window.Content = parent;
            try
            {
                var area = (Grid)type.GetField("imageArea", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
                var lane = (FrameworkElement)type.GetField("thumbnails", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
                var list = (ListBox)lane.GetType().GetField("pages", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(lane)!;
                AssertLegacyStyle(list);
                foreach (double width in new[] { 150d, 330d, 570d, 150d, 330d })
                {
                    area.ColumnDefinitions[0].Width = new(width);
                    await Layout();
                    var scroller = Find<ScrollViewer>(list)!;
                    scroller.ScrollToTop(); await Layout();
                    await Ready(() => preview.Thumbnails!.Visible.Count > 0 && preview.Thumbnails.Visible.All(row => row.Frame is not null));
                    var tiles = preview.Thumbnails!.Visible.Select(row => list.ItemContainerGenerator.ContainerFromIndex(row.PageIndex))
                        .OfType<FrameworkElement>().Where(row => row.IsVisible).ToArray();
                    bool grid = tiles.GroupBy(row => Math.Round(row.TranslatePoint(new Point(), list).Y)).Any(row => row.Count() > 1);
                    if (grid != (width >= 330)) throw new InvalidOperationException($"ActualSurfaceGrid:{main}:{width}");
                    scroller.ScrollToEnd();
                    await Ready(() => preview.Thumbnails!.Visible.Any(row => row.PageIndex == preview.SelectedImage!.Pages - 1 && row.Frame is not null));
                    checks.Add($"{(main ? "Main" : "DocumentWindow")}LegacyThumbnailStyleGridAndLastPage:{width}");
                }
                Capture(parent, Path.Combine(root, main ? "main-thumbnail-grid.png" : "document-thumbnail-grid.png"));
                var icons = new[] { "Preview.First", "Preview.Last", "Preview.Go", "Preview.Previous", "Preview.Next", "Preview.ZoomIn", "Preview.ZoomOut", "Preview.Rotate", "Preview.ShowThumbnails" };
                foreach (string id in icons)
                {
                    var button = Descendants(parent).OfType<Button>().Single(control => AutomationProperties.GetAutomationId(control) == id);
                    if (button.Content is not Image image || image.Source is not BitmapSource || string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)))
                        throw new InvalidOperationException("ToolbarResourceOrAccessibleName:" + id);
                }
                checks.Add(main ? "MainResourceButtonsKeepAccessibleNames" : "DocumentResourceButtonsKeepAccessibleNames");
                preview.ToggleThumbnailsCommand.Execute(null); await preview.ToggleThumbnailsCommand.ExecutionTask; await Layout();
                if (list.IsVisible || area.ColumnDefinitions[0].ActualWidth != 0) throw new InvalidOperationException("ThumbnailHideFailed");
                preview.ToggleThumbnailsCommand.Execute(null); await preview.ToggleThumbnailsCommand.ExecutionTask; await Layout();
                await Ready(() => list.IsVisible && preview.Thumbnails!.Visible.All(row => row.Frame is not null));
                checks.Add(main ? "MainThumbnailHideRestore" : "DocumentThumbnailHideRestore");
                if (Environment.GetEnvironmentVariable("DOCVIEW_CORRECTIONS_RESIZE_PROOF") == "1")
                    await PhysicalResizeProof.CheckAsync(window, surface, area.ColumnDefinitions[0], checks, main ? "Main" : "DocumentWindow");
                if (Environment.GetEnvironmentVariable("DOCVIEW_RESIZE_CANCEL_SEQUENCE_PROOF") == "1")
                    await ResizeCancellationProof.SurfaceAsync(window, surface, area.ColumnDefinitions[0], checks,
                        main ? "Main" : "DocumentWindow", () => preview.PageIndex, () => (preview.DetailGeneration, preview.Frame));
            }
            finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; }
        }
        var iconsType = assembly.GetType("DocView.Presentation.Wpf.CommandIcons", true)!;
        var commandMap = (Dictionary<string, string>)iconsType.GetField("Commands", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        foreach (string id in commandMap.Keys)
        {
            var first = (Image)iconsType.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [id])!;
            var second = (Image)iconsType.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [id])!;
            if (ReferenceEquals(first, second) || first.Source is not BitmapSource { IsFrozen: true }) throw new InvalidOperationException("IconVisualOwnership:" + id);
        }
        checks.Add($"AllPackagedCommandIconsDecodeAndKeepIndependentVisualOwnership:{commandMap.Count}");
        async Task Layout() { await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Loaded); await Task.Delay(100, token); }
        async Task Ready(Func<bool> ready) { while (!ready()) { token.ThrowIfCancellationRequested(); await Task.Delay(50, token); } await Layout(); }
    }

    internal static void AssertLegacyStyle(ListBox list)
    {
        if (list.Background is not SolidColorBrush { Color: var color } || color != Colors.AliceBlue ||
            list.BorderThickness != new Thickness(1) || list.Padding != new Thickness(0) ||
            list.FontFamily.Source != "Microsoft Sans Serif" || list.FontSize != 11 ||
            ScrollViewer.GetHorizontalScrollBarVisibility(list) != ScrollBarVisibility.Disabled || !VirtualizingPanel.GetIsVirtualizing(list))
            throw new InvalidOperationException("InconsistentLegacyThumbnailStyle");
    }
    internal static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        yield return node;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(node, i))) yield return child;
    }
    private static T? Find<T>(DependencyObject root) where T : DependencyObject => Descendants(root).OfType<T>().FirstOrDefault();
    internal static void Capture(FrameworkElement element, string path)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
}
