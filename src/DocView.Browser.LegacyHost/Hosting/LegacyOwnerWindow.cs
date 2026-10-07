using System.Runtime.InteropServices;
using DocView.Browser.Contracts;

namespace DocView.Browser.LegacyHost;

/// <summary>Only the host STA creates/attaches/resizes/disposes the system WebBrowser control.</summary>
/// <remarks>Native embedding scaffolding is not runtime acceptance. External parent deadlines/job handle a native
/// stall. No ObjectForScripting, third-party ActiveX, ShellExecute or certificate/auth bypass is introduced.</remarks>
internal sealed class LegacyOwnerWindow : Form
{
    private readonly BrowserCommand owner;
    private readonly HashSet<string> origins;
    private readonly WebBrowser browser;
    private bool initializing;

    internal LegacyOwnerWindow(BrowserCommand owner)
    {
        ValidateOwner(owner);
        this.owner = owner;
        origins = new(owner.Origins!, StringComparer.Ordinal);
        // Form.Show otherwise reapplies top-level ownership after OnHandleCreated/SetParent.
        // WinForms must also know this is a child; setting only the native style is insufficient.
        TopLevel = false;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new(owner.Width, owner.Height);
        browser = new WebBrowser
        {
            Dock = DockStyle.Fill,
            AllowWebBrowserDrop = false,
            IsWebBrowserContextMenuEnabled = false,
            WebBrowserShortcutsEnabled = false,
            ScriptErrorsSuppressed = true
        };
        browser.Navigating += DenyNavigation;
        browser.NewWindow += DenyNewWindow;
        browser.FileDownload += DenyDownload;
        Controls.Add(browser);
    }

    protected override bool ShowWithoutActivation => true;

    /// <summary>Ready is published only after Form.Show preserves the exact native WS_CHILD parent.</summary>
    internal void VerifyAttachment()
    {
        ValidateOwner(owner);
        if (GetParent(Handle) != (nint)owner.ParentHandle || (GetWindowLongW(Handle, -16) & 0x40000000) == 0)
            throw new InvalidOperationException("Legacy child attachment was not preserved.");
    }

    /// <summary>Creates the MSHTML document on this STA using only the fixed internal blank page before Ready.</summary>
    /// <remarks>No IPC/page input can grant this exception. The finite startup token bounds event completion;
    /// external owner/job deadline handles a non-returning COM call. Events are detached on this owning STA.</remarks>
    internal async Task InitializeAsync(CancellationToken token)
    {
        var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Completed(object? sender, WebBrowserDocumentCompletedEventArgs args)
        {
            if (args.Url?.AbsoluteUri == "about:blank" && browser.Url?.AbsoluteUri == "about:blank" &&
                browser.ReadyState == WebBrowserReadyState.Complete) complete.TrySetResult();
        }
        initializing = true;
        browser.DocumentCompleted += Completed;
        try { browser.Navigate("about:blank"); await complete.Task.WaitAsync(token); }
        finally { initializing = false; browser.DocumentCompleted -= Completed; }
    }

    /// <summary>Native ownership is verified again at attachment; a window owner is not a WS_CHILD parent.</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ValidateOwner(owner);
        if (!AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(Handle),
            GetWindowDpiAwarenessContext((nint)owner.ParentHandle)))
            throw new InvalidOperationException("Legacy child DPI context differs from owner.");
        int style = GetWindowLongW(Handle, -16);
        Marshal.SetLastPInvokeError(0);
        int previous = SetWindowLongW(Handle, -16,
            (style | 0x40000000 | 0x04000000 | 0x02000000) & ~unchecked((int)0x80000000));
        if (previous == 0 && Marshal.GetLastPInvokeError() != 0)
            throw new InvalidOperationException("Cannot set legacy child style.");
        Marshal.SetLastPInvokeError(0);
        if (SetParent(Handle, (IntPtr)owner.ParentHandle) == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0)
            throw new InvalidOperationException("Cannot attach legacy child.");
        ResizeNative(owner.Width, owner.Height);
    }

    /// <summary>Rejects unsupported selector capabilities and all unverified resource-enabled navigation explicitly.</summary>
    internal BrowserNotice Apply(BrowserCommand command)
    {
        if (command.Bootstrap is not null || command.Kind == BrowserCommandKind.SelectionReply || command.SelectionReply is not null)
            return new(BrowserProtocol.Version, command.Id, BrowserState.Blocked, "LegacySelectionUnsupported");
        switch (command.Kind)
        {
            case BrowserCommandKind.Navigate:
                return new(BrowserProtocol.Version, command.Id, BrowserState.Blocked,
                    BrowserOrigins.Allows(command.Address!, origins) ? "LegacyResourcePolicyUnverified" : "OriginDenied");
            case BrowserCommandKind.Resize:
                ResizeNative(command.Width, command.Height);
                return new(BrowserProtocol.Version, command.Id, BrowserState.Ready);
            case BrowserCommandKind.Focus:
                browser.Focus();
                return new(BrowserProtocol.Version, command.Id, BrowserState.Ready);
            default: throw new InvalidDataException("Unexpected legacy command.");
        }
    }

    private void DenyNavigation(object? sender, WebBrowserNavigatingEventArgs e) =>
        e.Cancel = !initializing || e.Url?.AbsoluteUri != "about:blank";
    private static void DenyNewWindow(object? sender, System.ComponentModel.CancelEventArgs e) => e.Cancel = true;
    private static void DenyDownload(object? sender, EventArgs e) { if (sender is WebBrowser control) control.Stop(); }

    private static void ValidateOwner(BrowserCommand command)
    {
        if (!IsWindow((IntPtr)command.ParentHandle) ||
            GetWindowThreadProcessId((IntPtr)command.ParentHandle, out uint id) == 0 || id != command.ParentProcessId)
            throw new InvalidDataException("Invalid legacy parent.");
    }

    /// <summary>Matches this STA's child creation context to the verified owner before creating any child HWND/COM control.</summary>
    /// <remarks>Thread-only adjustment prevents cross-process SetParent DPI reset; process/global DPI is not changed.
    /// The bootstrap dispatcher already exists and keeps its original context. Teardown restores this thread's context.</remarks>
    internal static nint EnterOwnerDpi(BrowserCommand command)
    {
        ValidateOwner(command);
        nint context = GetWindowDpiAwarenessContext((nint)command.ParentHandle);
        if (context == 0) throw new InvalidOperationException("Owner DPI context unavailable.");
        nint previous = SetThreadDpiAwarenessContext(context);
        if (previous == 0) throw new InvalidOperationException("Cannot match owner DPI context.");
        return previous;
    }

    /// <summary>Restores only the owned STA after all child windows/COM controls have been disposed.</summary>
    internal static void RestoreDpi(nint context) => SetThreadDpiAwarenessContext(context);

    private void ResizeNative(int width, int height)
    {
        if (!SetWindowPos(Handle, IntPtr.Zero, 0, 0, width, height, 0x0004 | 0x0010))
            throw new InvalidOperationException("Cannot resize legacy child.");
    }

    /// <summary>Releases native event subscriptions and COM wrapper only on its creating message-loop thread.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            browser.Navigating -= DenyNavigation;
            browser.NewWindow -= DenyNewWindow;
            browser.FileDownload -= DenyDownload;
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern nint GetParent(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindowDpiAwarenessContext(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AreDpiAwarenessContextsEqual(nint first, nint second);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowLongW(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowLongW(IntPtr window, int index, int value);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after,
        int x, int y, int width, int height, uint flags);
}
