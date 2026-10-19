namespace DocView.Presentation.Core;

/// <summary>Window-local normalized image scroll position; independent of WPF units, decoder pixels or other windows.</summary>
/// <remarks>Fractions preserve the visible location across a restored image/zoom. Zero means the top/left edge.
/// Values must be finite and within zero..one; they never become file/database state.</remarks>
public sealed record ViewportScrollPosition(double Horizontal,double Vertical)
{
    /// <summary>Initial page position.</summary>
    public static ViewportScrollPosition Start {get;}=new(0,0);
    /// <summary>Rejects invalid visual state before placing it in the bounded per-variant dictionary.</summary>
    public void Validate()
    {if(!double.IsFinite(Horizontal)||!double.IsFinite(Vertical)||Horizontal is <0 or >1||Vertical is <0 or >1)
        throw new ArgumentOutOfRangeException(nameof(Horizontal));}
}
