namespace DocView.Infrastructure;

/// <summary>Separate bounded display/file projections. Raw is never forwarded to file or email state.</summary>
public sealed record ConsoleDiagnosticValue(string Raw, string Protected)
{
    /// <summary>Only the authorized live console formatter sees this textual projection.</summary>
    public override string ToString() => Raw;
}
