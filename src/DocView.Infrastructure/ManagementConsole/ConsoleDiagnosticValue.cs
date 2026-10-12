namespace DocView.Infrastructure;

/// <summary>Separate bounded raw/protected projections. Local file uses its policy; exports/mail use Protected.</summary>
public sealed record ConsoleDiagnosticValue(string Raw, string Protected)
{
    /// <summary>Only the authorized live console formatter sees this textual projection.</summary>
    public override string ToString() => Raw;
}
