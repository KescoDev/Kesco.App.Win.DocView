using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using DocView.Presentation.Core;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Opt-in metadata receipt for the actual frozen WPF detail, through the existing logger only.</summary>
internal static class DetailPublicationDiagnostics
{
    internal sealed record EdgeGeometryState(Guid SourceGeneration, int Page, int Rotation, int RasterWidth, int RasterHeight,
        double DisplayWidth, double DisplayHeight, double DpiX, double DpiY, EditorDetailViewport? Viewport, bool Annulled);

    internal static void WriteEdgeGeometry(ILogger logger, string surface, PageFrame frame, BitmapSource bitmap,
        DpiScale dpi, double width, double height, EditorDetailViewport? viewport, ref EdgeGeometryState? previous)
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_TIFF_EDGE_DIAGNOSTICS") != "1" || !logger.IsEnabled(LogLevel.Debug) || frame.SourceGeometry?.Space != "Pixels") return;
        try
        {
            var state = new EdgeGeometryState(frame.SourceGeneration, frame.SourceGeometry.PageIndex, frame.SourceGeometry.QuarterTurns,
                bitmap.PixelWidth, bitmap.PixelHeight, width, height, dpi.DpiScaleX, dpi.DpiScaleY, viewport, frame.IsAnnulled);
            if (state == previous) return; previous = state;
            logger.LogDebug("TIFF WPF geometry {SourceGeneration}: {Stage}, page {PageIndex}, rotation {Number}, DPI {DpiX}/{DpiY}, display {Width}x{Height}, annulled {Enabled}, format {Mode}",
                state.SourceGeneration, surface, state.Page, state.Rotation, state.DpiX, state.DpiY, width, height, state.Annulled, bitmap.Format.ToString());
            if (viewport is null) return;
            Geometry("Source", viewport.Source.X, viewport.Source.Y, viewport.Source.Width, viewport.Source.Height);
            Geometry("Placement", viewport.Placement.X, viewport.Placement.Y, viewport.Placement.Width, viewport.Placement.Height);
            void Geometry(string stage, double x, double y, double w, double h) =>
                logger.LogDebug("TIFF WPF ROI {SourceGeneration}: {Stage}, page {PageIndex}, x {Offset}, y {State}, {Width}x{Height}",
                    state.SourceGeneration, surface + stage, state.Page, x, y, w, h);
        }
        catch (Exception error)
        { try { logger.LogWarning("TIFF edge geometry diagnostics failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
    internal static void WriteEdges(ILogger logger, string surface, PageFrame frame, BitmapSource bitmap)
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_TIFF_EDGE_DIAGNOSTICS") != "1" || !logger.IsEnabled(LogLevel.Debug) || frame.SourceGeometry?.Space != "Pixels") return;
        try
        {
            byte[] pixel = new byte[4];
            var published = FrameEdgeSampling.Capture(bitmap.PixelWidth, bitmap.PixelHeight, bitmap.PixelWidth * 4, (x, y) =>
            {
                bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0); return BitConverter.ToUInt32(pixel);
            });
            Receipt(surface + "Frame", FrameEdgeSampling.Capture(frame.Pixels, frame.Width, frame.Height));
            Receipt(surface + "Bitmap", published);
            void Receipt(string stage, FrameEdgeSummary edge) =>
                logger.LogDebug("TIFF WPF edge aggregate {SourceGeneration}: {Stage}, page {PageIndex}, {Width}x{Height}, stride {Stride}, selected {HorizontalSamples}/{VerticalSamples}, dark {TopDark}/{BottomDark}/{LeftDark}/{RightDark}, alpha {MinimumAlpha}..{MaximumAlpha}",
                    frame.SourceGeneration, stage, frame.SourceGeometry.PageIndex, edge.Width, edge.Height, edge.Stride,
                    edge.HorizontalSamples, edge.VerticalSamples, edge.TopDark, edge.BottomDark, edge.LeftDark, edge.RightDark, edge.MinimumAlpha, edge.MaximumAlpha);
        }
        catch (Exception error)
        { try { logger.LogWarning("TIFF edge publication diagnostics failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
    internal static void Write(ILogger logger, string surface, object identity, BitmapSource bitmap,
        EditorDetailViewport viewport, DpiScale dpi, long generation, int imageId, int pageIndex, long revision, Guid pageId)
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_DETAIL_PUBLICATION_DIAGNOSTICS") != "1" || !logger.IsEnabled(LogLevel.Debug)) return;
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] row = new byte[checked(bitmap.PixelWidth * 4)];
            for (int y = 0; y < bitmap.PixelHeight; y++)
            {
                bitmap.CopyPixels(new Int32Rect(0, y, bitmap.PixelWidth, 1), row, row.Length, 0);
                hash.AppendData(row);
            }
            string backend = typeof(DetailPublicationDiagnostics).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(value => value.Key == "DocViewTiffBackend")?.Value ?? "UNKNOWN";
            string fingerprint = Convert.ToHexString(hash.GetHashAndReset());
            Guid operation = Guid.NewGuid();
            // Only existing reviewed primitive fields cross the protected logger. JSON remains subject to redaction.
            logger.LogDebug("Detail WPF receipt {OperationId}: {Operation}, {Stage}, {Mode}, generation {Generation}, image {ImageId}, page {PageIndex}, item {ItemId}, revision {State}, {Width}x{Height}, {DiagnosticFingerprint}, {Provider}, frozen {Enabled}, start {StartTick}, frequency {Frequency}",
                operation, "DetailWpfPublicationV1", "Publication", surface, generation, imageId, pageIndex, pageId, revision,
                bitmap.PixelWidth, bitmap.PixelHeight, fingerprint, backend, bitmap.IsFrozen, Stopwatch.GetTimestamp(), Stopwatch.Frequency);
            Rectangle("Source", viewport.Source.X, viewport.Source.Y, viewport.Source.Width, viewport.Source.Height);
            Rectangle("Placement", viewport.Placement.X, viewport.Placement.Y, viewport.Placement.Width, viewport.Placement.Height);
            Rectangle("RequestedRaster", 0, 0, viewport.Width, viewport.Height);
            Rectangle("DeviceDensity", 0, 0, dpi.DpiScaleX, dpi.DpiScaleY);
            string receipt = JsonSerializer.Serialize(new
            {
                Version = 1, OperationId = operation, Surface = surface, Identity = identity, RequestedViewport = viewport,
                bitmap.PixelWidth, bitmap.PixelHeight, bitmap.IsFrozen, dpi.DpiScaleX, dpi.DpiScaleY,
                DisplayedBgraSha256 = fingerprint, BuildTiffBackend = backend,
                WorkerBackend = "UNKNOWN_USE_PINNED_WORKER_DIAGNOSTICS", QualityPolicy = "CoverageGrayV1WhenAdmitted",
                QualityApplicability = "UNKNOWN_USE_SOURCE_TAGS", AggregateCounters = "UNKNOWN"
            });
            logger.LogDebug("Detail WPF publication receipt: {DetailPublicationReceipt}", receipt);
            void Rectangle(string stage, double x, double y, double width, double height) =>
                logger.LogDebug("Detail WPF receipt geometry {OperationId}: {Operation}, {Stage}, generation {Generation}, x {Offset}, y {Number}, {Width}x{Height}",
                    operation, "DetailWpfPublicationV1", stage, generation, x, y, width, height);
        }
        catch (Exception error)
        { try { logger.LogWarning("Detail publication diagnostics failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
}
