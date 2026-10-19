using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Явно включаемая квитанция метаданных фактического замороженного детального кадра WPF только через существующий журнал.</summary>
internal static class DetailPublicationDiagnostics
{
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
            // Через защищённое журналирование проходят только существующие проверенные простые поля. JSON по-прежнему требует сокрытия закрытых данных.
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
