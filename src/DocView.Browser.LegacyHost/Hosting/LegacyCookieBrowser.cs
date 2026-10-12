namespace DocView.Browser.LegacyHost;

/// <summary>Intercepts the native page-close event before MSHTML destroys its document.</summary>
/// <remarks>No ObjectForScripting, HTTP callback or JavaScript message bridge is installed.
/// The host reads Document.Cookie on its owning STA, just as legacy Web dialogs do.</remarks>
internal sealed class LegacyCookieBrowser : WebBrowser
{
    internal event EventHandler? PageClosing;
    protected override void WndProc(ref Message message)
    {
        // Exact ExtendedBrowserControl.WndProc/WBWantsToClose source path.
        // Read Document.Cookie before forwarding the native destroy notification.
        if (!Disposing && !IsDisposed && message.Msg == 0x210 && (message.WParam.ToInt64() & 0xffff) == 2)
            PageClosing?.Invoke(this, EventArgs.Empty);
        base.WndProc(ref message);
    }
}
