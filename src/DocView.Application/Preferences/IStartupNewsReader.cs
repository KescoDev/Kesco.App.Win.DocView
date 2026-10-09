namespace DocView.Application;

/// <summary>Original Documents URLsDALC ChangesURL (code2), without an invented fallback address.</summary>
public interface IStartupNewsReader
{
    /// <summary>Read-only configured legacy address; navigation has an independent explicit origin gate.</summary>
    Task<string?> ReadChangesAddressAsync(CancellationToken token);
}
