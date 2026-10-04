using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Validates closed worker acceleration diagnostics before structured logging; never accepts native driver text.</summary>
internal static class PreviewAccelerationLogging
{
    internal static void Write(ILogger logger, PreviewAccelerationOutcome outcome)
    {
        if (!Enum.IsDefined(outcome)) throw new InvalidDataException("Invalid preview acceleration outcome.");
        if (outcome == PreviewAccelerationOutcome.CpuDeviceFailure)
            logger.LogWarning("Preview GPU failed; CPU fallback used: {Outcome}", outcome);
        else if (outcome != PreviewAccelerationOutcome.NotAttempted)
            logger.LogDebug("Preview acceleration outcome: {Outcome}", outcome);
    }
}
