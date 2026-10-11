using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Opt-in metadata receipt for the actual frozen WPF detail, through the existing logger only.</summary>
internal static class DetailPublicationDiagnostics
{
    internal static void Write(ILogger logger, string surface, object identity, BitmapSource bitmap,
        EditorDetailViewport viewport, DpiScale dpi)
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
            string receipt = JsonSerializer.Serialize(new
            {
                Version = 1, Surface = surface, Identity = identity, RequestedViewport = viewport,
                bitmap.PixelWidth, bitmap.PixelHeight, bitmap.IsFrozen, dpi.DpiScaleX, dpi.DpiScaleY,
                DisplayedBgraSha256 = Convert.ToHexString(hash.GetHashAndReset()), BuildTiffBackend = backend,
                WorkerBackend = "UNKNOWN_USE_PINNED_WORKER_DIAGNOSTICS", QualityPolicy = "CoverageGrayV1WhenAdmitted",
                QualityApplicability = "UNKNOWN_USE_SOURCE_TAGS", AggregateCounters = "UNKNOWN"
            });
            logger.LogDebug("Detail WPF publication receipt: {DetailPublicationReceipt}", receipt);
        }
        catch (Exception error)
        { try { logger.LogWarning("Detail publication diagnostics failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
}
