using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

internal static class MainDetailQualityProof
{
    internal static async Task CheckAsync(Window window, PreviewViewModel preview, string source, string format, List<string> checks, CancellationToken token, ILogger logger)
    {
        var type = typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly.GetType("DocView.Presentation.Wpf.DocumentContentSurface", true)!;
        var surface = (FrameworkElement)type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
            .Invoke([preview, logger, null, null, null, false, null, null, null, null, false]);
        window.Width = 1800; window.Content = surface;
        try
        {
            for (int i = 0; i < 4; i++) await preview.ZoomAsync(1);
            await Ready(() => preview.DetailFrame is not null && preview.DetailViewport is not null);
            var detail = preview.DetailFrame!; var overview = preview.Frame!; var first = preview.DetailViewport!;
            if (detail.SourceGeometry != overview.SourceGeometry || ReferenceEquals(detail.Pixels, overview.Pixels))
                throw new InvalidOperationException("MainDetailNotSourceDerived");
            var image = Descendants<Image>(surface).FirstOrDefault(image => image.Source is BitmapSource bitmap &&
                bitmap.PixelWidth == detail.Width && bitmap.PixelHeight == detail.Height && bitmap.IsFrozen);
            if (image is null) throw new InvalidOperationException("MainDetailNotPublishedToWpf");
            checks.Add("MainSourceGeometryAndDetailPublishedToWpf");
            if (format == "TIF")
            { await Task.Run(() => GrayDetailReference.Check(source, detail, first), token); checks.Add("MainDetailMatchesIndependentGrayCoverage"); }
            var scroll = Descendants<ScrollViewer>(surface).First(item => item.GetValue(System.Windows.Automation.AutomationProperties.AutomationIdProperty) as string == "Preview.ImageViewport");
            scroll.ScrollToVerticalOffset(Math.Min(scroll.ScrollableHeight, scroll.VerticalOffset + 127));
            await Ready(() => preview.DetailFrame is not null && preview.DetailViewport?.Source != first.Source);
            if (!ReferenceEquals(overview, preview.Frame)) throw new InvalidOperationException("MainPanRebuiltOverview");
            checks.Add("MainSourceDetailPanRetainsOverview");
            await preview.RotateAsync();
            await Ready(() => preview.DetailFrame is not null && preview.DetailFrame.SourceGeometry?.QuarterTurns == preview.Frame?.SourceGeometry?.QuarterTurns);
            checks.Add("MainSourceDetailRotationAndFreshPublication");
            if (format == "TIF")
            {
                var rotated = preview.DetailFrame!; var rotatedViewport = preview.DetailViewport!;
                await Task.Run(() => GrayDetailReference.Check(source, rotated, rotatedViewport), token);
                checks.Add("MainRotatedDetailMatchesIndependentGrayCoverage");
            }
            preview.Clear();
            if (preview.DetailFrame is not null) throw new InvalidOperationException("MainDetailSurvivedClear");
            checks.Add("MainDetailInvalidatedOnDocumentClear");
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; }
        async Task Ready(Func<bool> predicate)
        { while (!predicate()) { token.ThrowIfCancellationRequested(); await Task.Delay(50, token); } }
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject owner) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(owner); i++)
        { var child = VisualTreeHelper.GetChild(owner, i); if (child is T match) yield return match; foreach (var nested in Descendants<T>(child)) yield return nested; }
    }
}
