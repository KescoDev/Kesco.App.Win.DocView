using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Forwards bounded worker-owned timing facts through the existing structured logger.</summary>
internal static class TiffDiagnosticLogging
{
    internal static void Write(ILogger logger, TiffRequestDiagnostics? diagnostics)
    {
        if (diagnostics is null || diagnostics.Version != 1 || !logger.IsEnabled(LogLevel.Debug)) return;
        if (!Guid.TryParseExact(diagnostics.OperationId, "N", out _) || diagnostics.Frequency <= 0 ||
            diagnostics.Identity is null || diagnostics.Identity.Backend is not ("Managed" or "Native") ||
            diagnostics.Identity.LibraryVersion.Length > 2048 || diagnostics.Stages is null || diagnostics.Stages.Length > 16 ||
            diagnostics.Stages.Any(stage => stage.Stage.Length > 64 || stage.StartTick < 0 || stage.DurationTicks < 0 || stage.Calls < 1))
            throw new InvalidDataException("Invalid optional worker diagnostics.");
        logger.LogDebug(new EventId(2104, "TiffBackendDiagnostics"),
            "Worker codec diagnostics {WorkerOperationId} {TiffBackend} {@TiffDiagnostics}",
            diagnostics.OperationId, diagnostics.Identity.Backend, diagnostics);
    }
}
