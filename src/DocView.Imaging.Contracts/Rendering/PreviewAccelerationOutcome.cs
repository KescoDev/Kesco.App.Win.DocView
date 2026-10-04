namespace DocView.Imaging.Contracts;

/// <summary>Closed diagnostic outcomes: no driver identifiers or arbitrary native exception text.</summary>
public enum PreviewAccelerationOutcome
{
    /// <summary>No GPU operation has been requested.</summary>
    NotAttempted,
    /// <summary>The actual hardware probe succeeded and the last draw completed with GPU readback.</summary>
    Gpu,
    /// <summary>No compatible context was available or initialization/probe failed.</summary>
    CpuUnavailable,
    /// <summary>Acceleration was explicitly disabled by the worker owner.</summary>
    CpuDisabled,
    /// <summary>The operation exceeded the device texture/target limits.</summary>
    CpuSizeLimit,
    /// <summary>A previously usable GPU failed; it stays disabled for this renderer lifetime.</summary>
    CpuDeviceFailure
}
