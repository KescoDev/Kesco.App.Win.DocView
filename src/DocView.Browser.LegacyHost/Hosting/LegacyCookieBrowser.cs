using System.Runtime.InteropServices;

namespace DocView.Browser.LegacyHost;

/// <summary>Intercepts the native page-close event before MSHTML destroys its document.</summary>
/// <remarks>No ObjectForScripting, HTTP callback or JavaScript message bridge is installed.
/// The host reads Document.Cookie on its owning STA, just as legacy Web dialogs do.</remarks>
internal sealed class LegacyCookieBrowser : WebBrowser
{
    internal event EventHandler? PageClosing;
    internal event Action<string, bool, int>? NavigationError;
    internal event Action<bool>? ScriptCloseRequested;
    internal bool IsLoading;
    private AxHost.ConnectionPointCookie? nativeCookie;
    protected override void CreateSink()
    {
        base.CreateSink();
        nativeCookie = new AxHost.ConnectionPointCookie(ActiveXInstance!, new NativeEvents(this), typeof(INativeEvents));
    }
    protected override void DetachSink() { nativeCookie?.Disconnect(); nativeCookie = null; base.DetachSink(); }
    [ComImport, Guid("34A715A0-6587-11D0-924A-0020AFC7AC4D"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface INativeEvents
    {
        [DispId(271)] void NavigateError([In, MarshalAs(UnmanagedType.IDispatch)] object dispatch,
            [In] ref object url, [In] ref object frame, [In] ref object status, [In, Out] ref bool cancel);
        [DispId(263)] void WindowClosing([In, MarshalAs(UnmanagedType.VariantBool)] bool child,
            [In, Out, MarshalAs(UnmanagedType.VariantBool)] ref bool cancel);
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class NativeEvents(LegacyCookieBrowser owner) : StandardOleMarshalObject, INativeEvents
    {
        public void NavigateError(object dispatch, ref object url, ref object frame, ref object status, ref bool cancel) =>
            owner.NavigationError?.Invoke(Convert.ToString(url) ?? "", ReferenceEquals(dispatch, owner.ActiveXInstance), Convert.ToInt32(status));
        public void WindowClosing(bool child, ref bool cancel)
        {
            owner.ScriptCloseRequested?.Invoke(child);
            // The embedded host belongs to the desktop, not to a frame. Cookie close is read before teardown.
            owner.PageClosing?.Invoke(owner, EventArgs.Empty); cancel = true;
        }
    }
    protected override void WndProc(ref Message message)
    {
        // WebBrowser deliberately rejects Control.UseWaitCursor. Keep this cursor local
        // to the embedded native view, without changing the application's DB cursor.
        if (message.Msg == 0x20 && IsLoading)
        {
            SetCursor(Cursors.WaitCursor.Handle); message.Result = new IntPtr(1); return;
        }
        // Exact ExtendedBrowserControl.WndProc/WBWantsToClose source path.
        // Read Document.Cookie before forwarding the native destroy notification.
        if (!Disposing && !IsDisposed && message.Msg == 0x210 && (message.WParam.ToInt64() & 0xffff) == 2)
            PageClosing?.Invoke(this, EventArgs.Empty);
        base.WndProc(ref message);
    }
    [DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr cursor);
}
