using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Проверяет замкнутую диагностику ускорения рабочего процесса до структурированного журнала; системный текст драйвера не принимает.</summary>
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
