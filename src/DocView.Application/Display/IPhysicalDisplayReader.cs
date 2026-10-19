namespace DocView.Application;

/// <summary>Device-pixel viewport bounds used to request platform display metadata without a window handle or UI dependency.</summary>
public readonly record struct PhysicalDisplayRegion(int Left, int Top, int Width, int Height)
{
    /// <summary>Rejects empty/overflowing geometry before passing the rectangle to a platform API.</summary>
    public void Validate()
    {
        if (Width <= 0 || Height <= 0 || (long)Left + Width > int.MaxValue || (long)Top + Height > int.MaxValue)
            throw new ArgumentException("Invalid display region.");
    }
}

/// <summary>Manufacturer-reported physical density along the current desktop axes; logical UI DPI is a separate measurement.</summary>
/// <remarks>Does not certify a manually calibrated display. Unknown metadata is represented by a null result, never by 96 DPI.</remarks>
public readonly record struct PhysicalDisplayDensity(double PixelsPerInchX, double PixelsPerInchY)
{
    /// <summary>Rejects unknown-as-zero/non-finite measurements before publication to a ViewModel.</summary>
    public void Validate()
    {
        if (!double.IsFinite(PixelsPerInchX) || !double.IsFinite(PixelsPerInchY) || PixelsPerInchX <= 0 || PixelsPerInchY <= 0)
            throw new ArgumentException("Invalid physical display density.");
    }
}

/// <summary>Platform port supplying optional physical facts for a viewport wholly inside one unambiguous display.</summary>
/// <remarks>The editor View owns and observes each call through one bounded queue. Implementations must avoid UI-thread
/// I/O, discard ambiguous or stale topology, and document cancellation limits of synchronous OS APIs. No document data is read.</remarks>
public interface IPhysicalDisplayReader
{
    /// <summary>Reads current display facts, or returns null when the platform cannot substantiate physical density.</summary>
    /// <param name="region">Measured viewport in desktop device pixels, not logical layout units.</param>
    /// <param name="cancellationToken">Owner cancellation/deadline, observed between platform calls.</param>
    /// <returns>Optional density; the caller owns the returned Task and rejects obsolete viewport results.</returns>
    Task<PhysicalDisplayDensity?> ReadAsync(PhysicalDisplayRegion region, CancellationToken cancellationToken);
}
