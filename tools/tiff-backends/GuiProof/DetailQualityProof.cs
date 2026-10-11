using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BitMiracle.LibTiff.Classic;
using DocView.Presentation.Core;

internal static class DetailQualityProof
{
    internal static async Task CheckAsync(DocumentEditorViewModel editor, FrameworkElement surface, string source,
        string format, List<string> checks, CancellationToken token)
    {
        var scroller = (ScrollViewer)surface.GetType().GetField("scroll", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!;
        var viewport = (EditorViewportLoadCoordinator)surface.GetType().GetField("viewport", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!;
        await editor.DisplayScaleCommand.ExecuteAsync(2d);
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail is not null);
        var detail = editor.CurrentRenderedDetail!; var placement = editor.CurrentDetailViewport!;
        var overview = editor.Frame;
        if (detail.SourceRegion is null || detail.Frame.Width > placement.Width || detail.Frame.Height > placement.Height)
            throw new InvalidOperationException("InvalidSourceDetailFrame");
        // Actual frozen WPF source, not only a ViewModel response.
        var images = Descendants<Image>(surface).Where(image => image.Source is System.Windows.Media.Imaging.BitmapSource bitmap &&
            bitmap.PixelWidth == detail.Frame.Width && bitmap.PixelHeight == detail.Frame.Height).ToArray();
        if (images.Length == 0) throw new InvalidOperationException("DetailNotPublishedToWpf");
        if (format == "TIF") VerifyRawReference(source, editor.ActivePage!, detail);
        checks.Add(format == "TIF" ? "SourceDetailMatchesIndependentRawTiffSamples" : "PdfSourceRoiPublishedToWpfIndependentRasterOraclePending");
        var before = placement.Source;
        scroller.ScrollToHorizontalOffset(Math.Min(scroller.ScrollableWidth, scroller.HorizontalOffset + 213));
        scroller.ScrollToVerticalOffset(Math.Min(scroller.ScrollableHeight, scroller.VerticalOffset + 127));
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail is not null && editor.CurrentDetailViewport?.Source != before);
        if (!ReferenceEquals(overview, editor.Frame)) throw new InvalidOperationException("PanRebuiltFullOverview");
        checks.Add("DetailPanRetainsOverviewAndPublishesCurrentRegion");
        for (int i = 0; i < 5; i++) scroller.ScrollToVerticalOffset(80 + i * 131);
        // ScrollTo queues layout; observing idle before that queued input runs is not completion.
        await surface.Dispatcher.InvokeAsync(surface.UpdateLayout, System.Windows.Threading.DispatcherPriority.Loaded);
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail is not null && editor.CurrentDetailViewport is { } candidate &&
            candidate.Placement.Y <= scroller.VerticalOffset + 0.000001 &&
            candidate.Placement.Bottom + 0.000001 >= scroller.VerticalOffset + scroller.ViewportHeight);
        var current = editor.CurrentDetailViewport!;
        if (current.Placement.Y > scroller.VerticalOffset + 0.000001 || current.Placement.Bottom + 0.000001 < scroller.VerticalOffset + scroller.ViewportHeight)
            throw new InvalidOperationException("LateDetailRegionPublished");
        checks.Add("RapidPanPublishesVisibleLatestDetail");
        long revision = editor.State!.Graph.Revision;
        await editor.RotateClockwiseCommand.ExecuteAsync();
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail?.GraphRevision == revision + 1);
        if (format == "TIF") VerifyRawReference(source, editor.ActivePage!, editor.CurrentRenderedDetail!);
        checks.Add("RotatedSourceDetailUsesFullPageOverlayCoordinates");
        await editor.UndoCommand.ExecuteAsync();
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail?.GraphRevision == revision + 2);
        await editor.FlipHorizontalCommand.ExecuteAsync();
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail?.GraphRevision == revision + 3);
        if (format == "TIF") VerifyRawReference(source, editor.ActivePage!, editor.CurrentRenderedDetail!);
        checks.Add("FlippedSourceDetailUsesCurrentFullPageGeometry");
        var crop = editor.ActivePage!.Crop;
        double x = format == "TIF" ? Math.Floor(crop.Width / 10) : crop.Width / 10;
        double y = format == "TIF" ? Math.Floor(crop.Height / 10) : crop.Height / 10;
        var cropped = new DocView.Domain.EditingRectangle(crop.X + x, crop.Y + y, crop.Width - 2 * x, crop.Height - 2 * y);
        await editor.CropCommand.ExecuteAsync(editor.CaptureCropIntent(cropped));
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail?.GraphRevision == revision + 4);
        if (editor.CurrentRenderedDetail!.SourceRegion!.Value.Intersect(cropped) != editor.CurrentRenderedDetail.SourceRegion)
            throw new InvalidOperationException("CroppedDetailOutsideCurrentCrop");
        if (format == "TIF") VerifyRawReference(source, editor.ActivePage!, editor.CurrentRenderedDetail!);
        checks.Add("CroppedFlippedDetailPublishesInsideCurrentSourceCrop");
        editor.SetAnnotationView(new(DocView.Domain.EditingAnnotationViewMode.Hidden));
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail is not null);
        if (format == "TIF") VerifyRawReference(source, editor.ActivePage!, editor.CurrentRenderedDetail!);
        editor.SetAnnotationView(new(DocView.Domain.EditingAnnotationViewMode.All));
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail is not null);
        checks.Add("AnnotationFilterChangePublishesOnlyCurrentDetail");
        await editor.UndoCommand.ExecuteAsync();
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail?.GraphRevision == revision + 5);
        await editor.UndoCommand.ExecuteAsync();
        await Ready(() => !viewport.IsWorking && editor.CurrentRenderedDetail?.GraphRevision == revision + 6);
        async Task Ready(Func<bool> ready)
        {
            while (!ready()) { token.ThrowIfCancellationRequested(); await Task.Delay(50, token); }
            await surface.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }
    private static void VerifyRawReference(string source, DocView.Domain.EditingPage page, DocView.Application.EditingRenderedPage detail)
    {
        using var file = Tiff.Open(source, "r");
        if (!file.SetDirectory((short)page.SourcePageIndex)) throw new InvalidOperationException("ReferencePageUnavailable");
        int width = file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        int rows = Math.Min(height, file.GetFieldDefaulted(TiffTag.ROWSPERSTRIP)[0].ToInt());
        var region = detail.SourceRegion!.Value;
        bool swapped = (page.Transform.QuarterTurns & 1) != 0;
        if (file.IsTiled() || file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() != 1 || rows < 1 ||
            (long)width * rows > 4 * 1024 * 1024 || (swapped ? region.Height : region.Width) != detail.Frame.Width ||
            (swapped ? region.Width : region.Height) != detail.Frame.Height)
            throw new InvalidOperationException("IndependentReferenceOutsideAdmittedGeometry");
        var strips = new Dictionary<int, int[]>(); long bytes = 0;
        for (int y = 0; y < detail.Frame.Height; y++) for (int x = 0; x < detail.Frame.Width; x++)
        {
            // Independent integer inverse D4, without using the product mapping helper.
            (int rx, int ry) = page.Transform.QuarterTurns switch
            { 0 => (x, y), 1 => (y, (int)region.Height - 1 - x), 2 => ((int)region.Width - 1 - x, (int)region.Height - 1 - y),
                _ => ((int)region.Width - 1 - y, x) };
            if (page.Transform.FlipX) rx = (int)region.Width - 1 - rx;
            if (page.Transform.FlipY) ry = (int)region.Height - 1 - ry;
            int sx = (int)region.X + rx, sy = (int)region.Y + ry, stripStart = sy / rows * rows;
            if (!strips.TryGetValue(stripStart, out var block))
            {
                long required = (long)width * rows * 4;
                if (strips.Count >= 16 || bytes + required > 64 * 1024 * 1024) { strips.Clear(); bytes = 0; }
                block = new int[checked(width * rows)];
                if (!file.ReadRGBAStrip(stripStart, block)) throw new InvalidOperationException("ReferenceDecodeFailed");
                strips.Add(stripStart, block); bytes += required;
            }
            int rgba = block[(Math.Min(rows, height - stripStart) - 1 - (sy - stripStart)) * width + sx];
            int offset = (y * detail.Frame.Width + x) * 4;
            byte[] expected = [(byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba, 255];
            for (int channel = 0; channel < 4; channel++) if (detail.Frame.Pixels[offset + channel] != expected[channel])
                throw new InvalidOperationException("SourceDetailDiffersFromIndependentRawSample");
        }
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T own) yield return own;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
