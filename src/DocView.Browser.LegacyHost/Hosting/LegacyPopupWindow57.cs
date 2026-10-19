using System.Runtime.InteropServices;
using System.Reflection;
using DocView.Browser.Contracts;

namespace DocView.Browser.LegacyHost;

/// <summary>Ограниченное системное всплывающее окно MSHTML с сохранением ppDisp, opener и cookie внутри процесса владельца браузера.</summary>
internal sealed class LegacyPopupWindow57 : Form
{
    private readonly LegacyCookieBrowser browser;
    private readonly BrowserApplicationIcon58 archiveIcon;
    private readonly IReadOnlySet<string> origins;
    private readonly nint desktopOwner;
    private readonly Action<string, string?, string?> observe;
    private HtmlWindow? errorWindow;
    private bool registered;
    internal object NativeBrowser
    {
        get
        {
            CreateControl(); browser.CreateControl(); var native = browser.NativeBrowser;
            if (!registered)
            {
                native.GetType().InvokeMember("RegisterAsBrowser", BindingFlags.SetProperty, null, native, [true]);
                registered = true;
            }
            return native;
        }
    }
    internal LegacyPopupWindow57(IReadOnlySet<string> origins, nint desktopOwner, Action<string, string?, string?> observe)
    {
        this.origins = origins; this.desktopOwner = desktopOwner; this.observe = observe;
        archiveIcon = BrowserApplicationIcon58.Load(); Icon = archiveIcon.Original;
        Text = "DocView"; Width = 720; Height = 520; ShowInTaskbar = false;
        browser = new() { Dock = DockStyle.Fill, AllowWebBrowserDrop = false, ScriptErrorsSuppressed = true,
            IsWebBrowserContextMenuEnabled = false, WebBrowserShortcutsEnabled = true };
        browser.Navigating += Navigating;
        browser.DocumentCompleted += Completed;
        browser.NavigationError += NavigationError;
        browser.ScriptCloseRequested += ScriptClose;
        browser.NewWindow += DenyNested;
        Controls.Add(browser);
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!IsWindow(desktopOwner)) throw new InvalidOperationException("Popup desktop owner is gone.");
        Marshal.SetLastPInvokeError(0); nint previous = SetWindowLongPtrW(Handle, -8, GetAncestor(desktopOwner, 2));
        if (previous == 0 && Marshal.GetLastPInvokeError() != 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        archiveIcon.Apply(Handle);
        observe("PopupIcon", null, "OriginalArchiveIco;Small=" + (SendMessageW(Handle, 0x7F, 0, 0) != 0)
            + ";Big=" + (SendMessageW(Handle, 0x7F, 1, 0) != 0));
    }
    private void Navigating(object? sender, WebBrowserNavigatingEventArgs args)
    {
        // Только начальный ppDisp без выполненного перехода может инициализировать about:blank. Цели HTTP сохраняют точное зафиксированное происхождение.
        bool blank = args.Url?.AbsoluteUri == "about:blank" && browser.Url is null;
        args.Cancel = !blank && (args.Url is null || !BrowserOrigins.IsHttp(args.Url) || !origins.Contains(BrowserOrigins.Origin(args.Url)));
        observe("PopupNavigation", args.Url?.AbsoluteUri, args.Cancel ? "Denied" : "Allowed");
    }
    private void Completed(object? sender, WebBrowserDocumentCompletedEventArgs args)
    {
        browser.AttachCursorWindows(); observe("PopupLoaded", args.Url?.AbsoluteUri, "Ready=" + browser.ReadyState);
        if (args.Url != browser.Url || browser.Document?.Window is not { } window || window == errorWindow) return;
        if (errorWindow is not null) errorWindow.Error -= ScriptError;
        errorWindow = window; window.Error += ScriptError;
    }
    private void ScriptError(object? sender, HtmlElementErrorEventArgs args)
    { args.Handled = true; observe("PopupScriptError", args.Url?.AbsoluteUri, args.Description + ";Line=" + args.LineNumber); }
    private void NavigationError(string address, bool main, int status) => observe("PopupNavigationError", address, "Main=" + main + ";Status=" + status);
    private void ScriptClose(bool child)
    {
        observe("PopupScriptClose", browser.Url?.AbsoluteUri, "OwnedPopupOnly");
        if (child) return;
        if (!Disposing && !IsDisposed) BeginInvoke((Action)Close);
    }
    private void DenyNested(object? sender, System.ComponentModel.CancelEventArgs args)
    { args.Cancel = true; observe("PopupDenied", browser.Url?.AbsoluteUri, "NestedPopupNotAdmitted"); }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            browser.Navigating -= Navigating; browser.DocumentCompleted -= Completed; browser.NavigationError -= NavigationError;
            browser.ScriptCloseRequested -= ScriptClose; browser.NewWindow -= DenyNested;
            if (errorWindow is not null) errorWindow.Error -= ScriptError; errorWindow = null;
            observe("PopupDispose", browser.Url?.AbsoluteUri, "ParentOrPopupOwnerDispose");
        }
        base.Dispose(disposing);
        if (disposing) archiveIcon.Dispose();
    }
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, uint message, nint parameter, nint data);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
}
