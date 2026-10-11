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
        // Primitive bounded projections survive the existing protected file policy. The
        // worker CommandId joins these stages to the parent's inherited RequestId/OperationId.
        foreach (var stage in diagnostics.Stages)
            logger.LogDebug(new EventId(2105, "TiffStageTiming"),
                "Worker timing {CommandId}: {Provider}, {Stage}, start {StartTick}, duration {DurationTicks}, frequency {Frequency}, calls {Count}, aggregation {Mode}",
                Guid.ParseExact(diagnostics.OperationId, "N"), diagnostics.Identity.Backend, stage.Stage,
                stage.StartTick, stage.DurationTicks, diagnostics.Frequency, stage.Calls, stage.Aggregation);
        if (diagnostics.LibraryCalls is { } calls)
        {
            if (calls.Clock != "Stopwatch" || calls.Intervals is null || calls.Intervals.Length > 32 || calls.DroppedEvents < 0 ||
                calls.Calls != calls.Intervals.Length + calls.DroppedEvents || calls.Complete != (calls.DroppedEvents == 0) ||
                calls.Intervals.Any(span => span.Library is not ("LibTiffNET" or "NativeLibtiffShim" or "DotNetZlib") ||
                    span.StartTick < 0 || span.DurationTicks < 0 || span.Outcome is not ("Returned" or "Threw")))
                throw new InvalidDataException("Invalid optional direct-library capture.");
            logger.LogDebug(new EventId(2107, "TiffLibraryCapture"),
                "Direct-library capture {CommandId}: calls {Count}, dropped {DroppedCount}, complete {Matches}, scope {Mode}",
                Guid.ParseExact(diagnostics.OperationId, "N"), calls.Calls, calls.DroppedEvents, calls.Complete,
                "SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction");
            foreach (var span in calls.Intervals)
                logger.LogDebug(new EventId(2106, "TiffLibraryInterval"),
                    "Direct-library call {CommandId}: {Provider}, start {StartTick}, duration {DurationTicks}, frequency {Frequency}, outcome {Outcome}",
                    Guid.ParseExact(diagnostics.OperationId, "N"), span.Library, span.StartTick, span.DurationTicks,
                    diagnostics.Frequency, span.Outcome);
        }
    }
}
