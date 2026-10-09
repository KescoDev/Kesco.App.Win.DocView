using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Owns one view's visibility subscription, borrowing the existing bounded local display owner.</summary>
/// <remarks>The caller initializes after loading display preferences and disposes before/at view close.
/// No async work, source reads, decoder/cache mutation or broadcast to other open views.</remarks>
public sealed class ThumbnailPreferenceBinding : IDisposable
{
    private readonly PreviewViewModel preview;
    private readonly WorkspaceDisplayViewModel display;
    private readonly Func<bool> canCapture;
    private bool initialized, applying, closed;
    /// <summary>Connects one view; the optional lifetime predicate prevents captures during its parent's shutdown.</summary>
    public ThumbnailPreferenceBinding(PreviewViewModel preview, WorkspaceDisplayViewModel display, Func<bool>? canCapture = null)
    {
        this.preview = preview; this.display = display; this.canCapture = canCapture ?? (() => true);
        preview.PropertyChanged += Changed;
    }
    /// <summary>Accepts only the first loaded snapshot; reopening another view does not mutate this one's choice.</summary>
    public void Initialize()
    {
        if (closed || initialized) return;
        initialized = applying = true;
        try { preview.ApplyThumbnailPreference(display.Current.Layout.ShowPagesPanel); }
        finally { applying = false; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (closed || !initialized || applying || !canCapture() || args.PropertyName != nameof(PreviewViewModel.ThumbnailsVisible)) return;
        display.SetLayout(display.Current.Layout with { ShowPagesPanel = preview.ThumbnailsVisible });
    }
    /// <summary>Detaches the borrowed view and never disposes its preview or shared display owner.</summary>
    public void Dispose() { if (closed) return; closed = true; preview.PropertyChanged -= Changed; }
}
