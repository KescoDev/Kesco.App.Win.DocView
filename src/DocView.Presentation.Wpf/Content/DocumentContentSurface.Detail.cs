using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentContentSurface
{
    private readonly Canvas sourceDetailLayer = new() { IsHitTestVisible = false };
    private readonly Image sourceDetailImage = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private PageFrame? displayedDetail;
    private DetailPublicationDiagnostics.EdgeGeometryState? detailEdgeGeometry;
    private DispatcherOperation? detailMeasure;
    internal void ResizeStateChanged(bool deferred)
    { if (deferred) { detailMeasure?.Abort(); detailMeasure = null; } else QueueSourceDetail(); }
    private void QueueSourceDetail()
    {
        if (closing) return;
        if (detailMeasure?.Status == DispatcherOperationStatus.Pending) return;
        detailMeasure = Dispatcher.InvokeAsync(() =>
        {
            detailMeasure = null;
            if (closing || ImageResizeGesture.IsDeferred(this)) return;
            if (preview.Frame is not { } overview || imageArea.Visibility != Visibility.Visible ||
                scroll.ViewportWidth <= 0 || scroll.ViewportHeight <= 0 || !double.IsFinite(page.Width))
            { preview.SetDetailViewport(null); return; }
            var dpi = VisualTreeHelper.GetDpi(this);
            var metrics = new EditorViewportMetrics(scroll.ViewportWidth, scroll.ViewportHeight, dpi.DpiScaleX, dpi.DpiScaleY);
            preview.SetDetailViewport(preview.CalculateDetailViewport(page.Width, page.Width * overview.Height / overview.Width,
                metrics, scroll.HorizontalOffset, scroll.VerticalOffset));
        }, DispatcherPriority.Loaded);
    }
    private void RenderSourceDetail()
    {
        var detail = preview.DetailFrame; var viewport = preview.DetailViewport;
        if (!ReferenceEquals(displayedDetail, detail))
        {
            displayedDetail = detail;
            if (detail is null) sourceDetailImage.Source = null;
            else
            {
                var bitmap = BitmapSource.Create(detail.Width, detail.Height, 96, 96, PixelFormats.Bgra32, null, detail.Pixels, detail.Width * 4);
                bitmap.Freeze(); sourceDetailImage.Source = AnnulledPageImage.Apply(detail, bitmap);
                DetailPublicationDiagnostics.WriteEdges(logger, "Detail", detail, (BitmapSource)sourceDetailImage.Source);
                if (viewport is not null) DetailPublicationDiagnostics.Write(logger, "Main", new
                { preview.SelectedVariant, preview.PageIndex, preview.QuarterTurns, preview.DetailGeneration, detail.SourceGeometry, detail.SourceEvidence },
                    bitmap, viewport, VisualTreeHelper.GetDpi(this), preview.DetailGeneration,
                    preview.SelectedVariant?.Value ?? 0, preview.PageIndex, detail.SourceEvidence?.Stamp.LastWriteUtcTicks ?? 0, Guid.Empty);
            }
        }
        if (viewport is not null && preview.Frame is { } frame)
        {
            sourceDetailLayer.Width = page.Width; sourceDetailLayer.Height = page.Width * frame.Height / frame.Width;
            sourceDetailImage.Width = viewport.Placement.Width; sourceDetailImage.Height = viewport.Placement.Height;
            Canvas.SetLeft(sourceDetailImage, viewport.Placement.X); Canvas.SetTop(sourceDetailImage, viewport.Placement.Y);
            if (detail is not null && sourceDetailImage.Source is BitmapSource bitmap)
                DetailPublicationDiagnostics.WriteEdgeGeometry(logger, "Detail", detail, bitmap, VisualTreeHelper.GetDpi(this),
                    viewport.Placement.Width, viewport.Placement.Height, viewport, ref detailEdgeGeometry);
        }
        else { sourceDetailLayer.Width = 0; sourceDetailLayer.Height = 0; }
    }
}
