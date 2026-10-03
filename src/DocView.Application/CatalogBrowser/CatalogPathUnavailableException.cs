namespace DocView.Application;

/// <summary>A previously valid catalog type no longer exists; distinct from malformed hierarchy or provider failure.</summary>
/// <remarks>Navigation may try a captured ancestor under unchanged filters. Other access/cancellation failures
/// must remain errors and must not be converted into a broader archive context.</remarks>
public sealed class CatalogPathUnavailableException : Exception
{
    /// <summary>Creates the non-sensitive missing-path outcome without database SQL or captions.</summary>
    public CatalogPathUnavailableException() : base("The catalog type no longer exists.") { }
}
