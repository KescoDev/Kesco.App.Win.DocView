using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>One view borrows loaded defaults; main alone captures successful frames into the bounded local save queue.</summary>
public sealed class PreviewLoadPreferenceBinding : IDisposable
{
    private readonly PreviewViewModel preview;
    private readonly WorkspaceDisplayViewModel display;
    private readonly bool capture;
    private readonly Func<bool> active;
    private bool initialized, closed;
    /// <summary>Child views may restore defaults but never overwrite main's persisted last viewport.</summary>
    public PreviewLoadPreferenceBinding(PreviewViewModel preview, WorkspaceDisplayViewModel display, bool capture,
        Func<bool>? active = null)
    { this.preview = preview; this.display = display; this.capture = capture; this.active = active ?? (() => true);
        preview.PropertyChanged += Changed; preview.ViewportPositionCaptured += ScrollCaptured; }
    /// <summary>Profile initialization never navigates, renders or changes the current frame.</summary>
    public void Initialize()
    { if (closed || initialized) return; initialized = true; Apply(); }
    /// <summary>Explicit confirmed default change, leaving the active viewport untouched.</summary>
    public void Apply()
    { if (!closed && active()) preview.ApplyLoadPreferences(display.Current.Layout, capture ? display.Current.LastViewport : null); }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(PreviewViewModel.Frame) or nameof(PreviewViewModel.IsBusy)) Capture();
    }
    private void ScrollCaptured(object? sender, EventArgs args) => Capture();
    private void Capture()
    {
        if (closed || !initialized || !capture || !active()) return;
        if (preview.CaptureLastViewport() is { } value) display.SetLastViewport(value);
    }
    /// <summary>Removes only this view's borrowed subscription.</summary>
    public void Dispose() { if (closed) return; closed = true; preview.PropertyChanged -= Changed; preview.ViewportPositionCaptured -= ScrollCaptured; }
}
