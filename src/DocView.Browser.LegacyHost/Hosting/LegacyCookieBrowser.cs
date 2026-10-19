using System.Runtime.InteropServices;

namespace DocView.Browser.LegacyHost;

/// <summary>Перехватывает системное событие закрытия страницы до уничтожения документа MSHTML.</summary>
/// <remarks>No ObjectForScripting, HTTP callback or JavaScript message bridge is installed.
/// The host reads Document.Cookie on its owning STA, just as legacy Web dialogs do.</remarks>
internal sealed class LegacyCookieBrowser : WebBrowser
{
    internal event EventHandler? PageClosing;
    internal event Action<string, bool, int>? NavigationError;
    internal event Action<bool>? ScriptCloseRequested;
    internal event Action<string>? NativeInput;
    internal delegate void NativeNavigation59(string address, bool main, nint frameIdentity, bool post, ref bool cancel);
    internal event NativeNavigation59? BeforeNavigation59;
    internal event Action<string, bool, nint>? Navigated59;
    internal event Action<string, bool, nint>? Completed59;
    internal delegate void PopupRequest(ref object dispatch, ref bool cancel, uint flags, string context, string address);
    internal event PopupRequest? PopupRequested;
    internal object NativeBrowser => ActiveXInstance!;
    internal bool IsLoading;
    internal bool IsDesktopWaiting;
    internal event Action<bool, bool>? CursorQuery;
    private bool? lastCursorWait;
    private readonly List<CursorWindow> cursorWindows = [];
    internal void AttachCursorWindows()
    {
        if (!IsHandleCreated || Disposing || IsDisposed) return;
        foreach (var stale in cursorWindows.Where(x => x.Handle == IntPtr.Zero || !IsWindow(x.Handle)).ToArray())
        { stale.ReleaseHandle(); cursorWindows.Remove(stale); }
        int visited = 0;
        EnumChildWindows(Handle, (child, _) =>
        {
            if (++visited > 256 || cursorWindows.Count >= 32) return false;
            uint thread = GetWindowThreadProcessId(child, out uint process);
            if (process != Environment.ProcessId || thread != GetCurrentThreadId() || cursorWindows.Any(x => x.Handle == child)) return true;
            var name = new System.Text.StringBuilder(128); GetClassName(child, name, name.Capacity);
            if (name.ToString() == "Internet Explorer_Server") cursorWindows.Add(new CursorWindow(this, child));
            return true;
        }, IntPtr.Zero);
    }
    private sealed class CursorWindow : NativeWindow
    {
        private readonly LegacyCookieBrowser owner;
        internal CursorWindow(LegacyCookieBrowser owner, IntPtr handle)
        { this.owner = owner; AssignHandle(handle); }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg is 0x201 or 0x202 or 0x204 or 0x205 or 0x100 or 0x101 or 0x7)
                owner.NativeInput?.Invoke(message.Msg is 0x201 or 0x202 or 0x204 or 0x205 ? "MouseButton" : message.Msg is 0x100 or 0x101 ? "KeyDown" : "Focus");
            if (message.Msg == 0x20)
            {
                bool wait = owner.IsLoading || owner.IsDesktopWaiting;
                if (wait) { SetCursor(Cursors.WaitCursor.Handle); message.Result = new IntPtr(1); }
                else base.WndProc(ref message);
                owner.ReportCursor(wait); return;
            }
            base.WndProc(ref message);
        }
    }
    private void ReportCursor(bool wait)
    {
        if (lastCursorWait == wait) return;
        lastCursorWait = wait; CursorQuery?.Invoke(wait, GetCursor() == Cursors.WaitCursor.Handle);
    }
    internal void SetDesktopWait(bool waiting)
    {
        IsDesktopWaiting = waiting; SetCursor(waiting || IsLoading ? Cursors.WaitCursor.Handle : Cursors.Default.Handle);
    }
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
        [DispId(250)] void BeforeNavigate2([In, MarshalAs(UnmanagedType.IDispatch)] object dispatch,
            [In] ref object url, [In] ref object flags, [In] ref object targetFrameName,
            [In] ref object postData, [In] ref object headers, [In, Out, MarshalAs(UnmanagedType.VariantBool)] ref bool cancel);
        [DispId(252)] void NavigateComplete2([In, MarshalAs(UnmanagedType.IDispatch)] object dispatch, [In] ref object url);
        [DispId(259)] void DocumentComplete([In, MarshalAs(UnmanagedType.IDispatch)] object dispatch, [In] ref object url);
        [DispId(271)] void NavigateError([In, MarshalAs(UnmanagedType.IDispatch)] object dispatch,
            [In] ref object url, [In] ref object frame, [In] ref object status, [In, Out] ref bool cancel);
        [DispId(263)] void WindowClosing([In, MarshalAs(UnmanagedType.VariantBool)] bool child,
            [In, Out, MarshalAs(UnmanagedType.VariantBool)] ref bool cancel);
        [DispId(273)] void NewWindow3([In, Out, MarshalAs(UnmanagedType.IDispatch)] ref object dispatch,
            [In, Out, MarshalAs(UnmanagedType.VariantBool)] ref bool cancel, [In] uint flags,
            [In, MarshalAs(UnmanagedType.BStr)] string context, [In, MarshalAs(UnmanagedType.BStr)] string address);
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class NativeEvents(LegacyCookieBrowser owner) : StandardOleMarshalObject, INativeEvents
    {
        public void BeforeNavigate2(object dispatch, ref object url, ref object flags, ref object targetFrameName,
            ref object postData, ref object headers, ref bool cancel)
        {
            var identity = owner.IdentifyFrame59(dispatch);
            owner.BeforeNavigation59?.Invoke(Convert.ToString(url) ?? "", identity.Main, identity.Identity,
                postData is byte[] { Length: > 0 }, ref cancel);
        }
        public void NavigateComplete2(object dispatch, ref object url)
        {
            var identity = owner.IdentifyFrame59(dispatch);
            owner.Navigated59?.Invoke(Convert.ToString(url) ?? "", identity.Main, identity.Identity);
        }
        public void DocumentComplete(object dispatch, ref object url)
        {
            var identity = owner.IdentifyFrame59(dispatch);
            owner.Completed59?.Invoke(Convert.ToString(url) ?? "", identity.Main, identity.Identity);
        }
        public void NavigateError(object dispatch, ref object url, ref object frame, ref object status, ref bool cancel) =>
            owner.NavigationError?.Invoke(Convert.ToString(url) ?? "", owner.IdentifyFrame59(dispatch).Main, Convert.ToInt32(status));
        public void WindowClosing(bool child, ref bool cancel)
        {
            owner.ScriptCloseRequested?.Invoke(child);
            // Встроенный узел принадлежит рабочему столу, а не кадру. Признак закрытия в Cookie читается до завершения работы.
            owner.PageClosing?.Invoke(owner, EventArgs.Empty); cancel = true;
        }
        public void NewWindow3(ref object dispatch, ref bool cancel, uint flags, string context, string address)
        {
            cancel = true;
            owner.PopupRequested?.Invoke(ref dispatch, ref cancel, flags, context, address);
        }
    }
    // The target frame name and URL do not identify the emitting COM browser (unnamed iframes are common).
    private (bool Main, nint Identity) IdentifyFrame59(object dispatch)
    {
        nint frame = 0, root = 0;
        try
        {
            frame = Marshal.GetIUnknownForObject(dispatch); root = Marshal.GetIUnknownForObject(ActiveXInstance!);
            return (frame == root, frame);
        }
        finally { if (root != 0) Marshal.Release(root); if (frame != 0) Marshal.Release(frame); }
    }
    protected override void WndProc(ref Message message)
    {
        // WebBrowser намеренно отвергает Control.UseWaitCursor. Ограничиваем курсор встроенным
        // собственным представлением без изменения курсора базы данных приложения.
        if (message.Msg == 0x20)
        {
            bool wait = IsLoading || IsDesktopWaiting;
            if (wait) { SetCursor(Cursors.WaitCursor.Handle); message.Result = new IntPtr(1); }
            else base.WndProc(ref message);
            ReportCursor(wait);
            return;
        }
        // Точный исходный путь ExtendedBrowserControl.WndProc/WBWantsToClose.
        // Читаем Document.Cookie до передачи собственного уведомления об уничтожении.
        if (!Disposing && !IsDisposed && message.Msg == 0x210 && (message.WParam.ToInt64() & 0xffff) == 2)
            PageClosing?.Invoke(this, EventArgs.Empty);
        base.WndProc(ref message);
    }
    [DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("user32.dll")] private static extern IntPtr GetCursor();
    protected override void Dispose(bool disposing)
    {
        if (disposing) { foreach (var child in cursorWindows) child.ReleaseHandle(); cursorWindows.Clear(); CursorQuery = null; NativeInput = null; }
        base.Dispose(disposing);
    }
    private delegate bool ChildWindowVisitor(IntPtr hwnd, IntPtr argument);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, ChildWindowVisitor visit, IntPtr argument);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int maximum);
}
