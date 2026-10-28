using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

/// <summary>One legitimate physical caption click on an already verified owned test window; never forces foreground policy.</summary>
internal static class OwnedCaptionActivation
{
    internal sealed record Result(string Status, bool RaisedWithoutActivation, int MoveEventsAccepted, int ClickEventsAccepted,
        long ForegroundBefore, long ForegroundAfter, Point? CaptionPoint, Rectangle OriginalBounds);

    internal static Result Activate(IntPtr hwnd, int pid, Action requireOwnedRoot, Action<string, string> requireClearInput, Action<object> record)
    {
        requireOwnedRoot(); RequireNativeContext(hwnd, pid);
        Rectangle original = Bounds(hwnd);
        IntPtr before = GetForegroundWindow();
        if (before == hwnd) return new("ALREADY_EXACT_OWNED_FOREGROUND", false, 0, 0, before.ToInt64(), before.ToInt64(), null, original);

        bool raised = false;
        var point = FindVisibleCaptionPoint(hwnd, pid, original);
        if (point is null)
        {
            requireClearInput("activate-owned-raise", "BeforeOwnedRevalidation");
            Revalidate(); requireClearInput("activate-owned-raise", "ImmediatelyBeforeSetWindowPos");
            // HWND_TOP, never HWND_TOPMOST. No activation, movement, resize or owner-Z-order change.
            if (!SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0213)) throw new InvalidOperationException("Owned non-activating raise failed.");
            raised = true;
            record(new { Action = "RaiseOnlyOwnedWindowWithoutActivation", Hwnd = hwnd.ToInt64(), InsertAfter = "HWND_TOP", Flags = "NOMOVE|NOSIZE|NOACTIVATE|NOOWNERZORDER", Utc = DateTime.UtcNow });
            Thread.Sleep(60); Revalidate();
            point = FindVisibleCaptionPoint(hwnd, pid, original);
        }
        if (point is null) throw new InvalidOperationException("No uncovered native HTCAPTION point in owned titlebar; no input injected.");
        Point selected = point.Value;
        record(new { Action = "OwnedNativeCaptionPointObserved", Hwnd = hwnd.ToInt64(), Point = selected, HitTest = "HTCAPTION=2", Bounds = original });
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        if (width <= 1 || height <= 1) throw new InvalidOperationException("Virtual desktop coordinates unavailable.");
        int x = (int)Math.Round((selected.X - left) * 65535d / (width - 1));
        int y = (int)Math.Round((selected.Y - top) * 65535d / (height - 1));
        if (x is < 0 or > 65535 || y is < 0 or > 65535) throw new InvalidOperationException("Caption point outside actual virtual desktop.");
        int moved = Send([Mouse(x, y, 0xC001)], "activate-owned-caption-move", selected, false);

        if (!GetCursorPos(out var actual) || Math.Abs(actual.X - selected.X) > 1 || Math.Abs(actual.Y - selected.Y) > 1)
            throw new InvalidOperationException("Cursor did not reach the bounded caption point; no click/retry.");
        // Absolute normalized coordinates can quantize by one pixel. The actual point must independently
        // remain exact owned HTCAPTION; no second movement or coordinate supplied by the caller is used.
        Point clickPoint = new(actual.X, actual.Y);
        int clicked = Send([Mouse(0, 0, 2), Mouse(0, 0, 4)], "activate-owned-caption-click", clickPoint, true);
        var watch = Stopwatch.StartNew();
        while (GetForegroundWindow() != hwnd && watch.ElapsedMilliseconds < 750) { Thread.Sleep(25); Revalidate(); }
        Revalidate();
        IntPtr after = GetForegroundWindow();
        record(new { Action = "OwnedCaptionActivationForegroundObserved", ExpectedHwnd = hwnd.ToInt64(), ActualHwnd = after.ToInt64(), Match = after == hwnd, Utc = DateTime.UtcNow });
        if (after != hwnd) throw new InvalidOperationException("One physical owned-caption click did not produce exact owned foreground; no retry or policy bypass.");
        return new("EXACT_OWNED_FOREGROUND_OBSERVED_REQUIRES_REVIEW", raised, moved, clicked, before.ToInt64(), after.ToInt64(), clickPoint, original);

        void Revalidate()
        {
            requireOwnedRoot(); RequireNativeContext(hwnd, pid);
            if (Bounds(hwnd) != original) throw new InvalidOperationException("Owned bounds moved/resized during caption activation.");
        }
        int Send(INPUT[] events, string batch, Point hitPoint, bool requireCursor)
        {
            requireClearInput(batch, "BeforeOwnedCaptionRevalidation");
            Revalidate(); CheckCaption();
            requireClearInput(batch, "BeforeFinalCaptionHitCheck");
            CheckCaption(); // Actual WindowFromPoint/titlebar/HTCAPTION check after held-input guard.
            requireClearInput(batch, "ImmediatelyBeforeSendInput");
            uint accepted = SendInput((uint)events.Length, events, Marshal.SizeOf<INPUT>());
            record(new { Action = batch, RequestedEvents = events.Length, AcceptedEvents = accepted, LastWin32Error = Marshal.GetLastWin32Error(), Hwnd = hwnd.ToInt64(), Point = hitPoint, Utc = DateTime.UtcNow });
            Thread.Sleep(90);
            requireClearInput(batch, "AfterBatch");
            if (accepted != events.Length) throw new InvalidOperationException("Caption batch partially/rejected; no retry or corrective releases.");
            return (int)accepted;

            void CheckCaption()
            {
                RequireNativeContext(hwnd, pid);
                if (Bounds(hwnd) != original || !IsCaptionPoint(hwnd, pid, hitPoint, original)) throw new InvalidOperationException("Point is covered, changed, or no longer exact owned HTCAPTION; no input.");
                if (requireCursor && (!GetCursorPos(out var cursor) || cursor.X != hitPoint.X || cursor.Y != hitPoint.Y)) throw new InvalidOperationException("Cursor moved before the single caption click.");
            }
        }
    }

    private static Rectangle Bounds(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var r) || r.Right <= r.Left || r.Bottom <= r.Top) throw new InvalidOperationException("Positive owned native bounds required.");
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }
    private static void RequireNativeContext(IntPtr hwnd, int pid)
    {
        GetWindowThreadProcessId(hwnd, out uint actual);
        if (actual != pid || !IsWindowVisible(hwnd) || !IsWindowEnabled(hwnd) || IsIconic(hwnd) || !GetCursorPos(out _))
            throw new InvalidOperationException("Exact owned enabled non-minimized visible window and interactive desktop required.");
        // Read-only desktop/station queries: never switch desktop, attach threads or change security/focus policy.
        using var input = OpenInputDesktop(0, false, 1);
        if (input.IsInvalid || ObjectName(input.DangerousGetHandle()) != "Default" || ObjectName(GetThreadDesktop(GetCurrentThreadId())) != "Default"
            || ObjectName(GetProcessWindowStation()) != "WinSta0") throw new InvalidOperationException("Only current Default input desktop on WinSta0 is allowed; secure/other desktops are refused.");
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) throw new InvalidOperationException("Actual foreground unavailable.");
        GetWindowThreadProcessId(foreground, out uint foregroundPid);
        if (foreground != hwnd && foregroundPid != pid)
        {
            using var p = Process.GetProcessById(checked((int)foregroundPid));
            string name = p.ProcessName;
            var klass = new StringBuilder(256);
            if (GetClassNameW(foreground, klass, klass.Capacity) == 0) throw new InvalidOperationException("Cannot validate foreign foreground class; no activation.");
            if (new[] { "consent", "LogonUI", "CredentialUIBroker", "winlogon", "SecurityHealthHost" }.Any(x => x.Equals(name, StringComparison.OrdinalIgnoreCase))
                || klass.ToString() is "#32770" or "Credential Dialog Xaml Host" || klass.ToString().Contains("Credential", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Auth/security/foreign dialog foreground refused; no activation/input.");
        }
    }
    private static string ObjectName(IntPtr handle)
    {
        var text = new StringBuilder(256);
        if (handle == IntPtr.Zero || !GetUserObjectInformationW(handle, 2, text, text.Capacity * 2, out _)) throw new InvalidOperationException("Input desktop/station query failed.");
        return text.ToString();
    }
    private static Rectangle Caption(IntPtr hwnd)
    {
        var info = new TITLEBARINFO { Size = (uint)Marshal.SizeOf<TITLEBARINFO>(), State = new uint[6] };
        if (!GetTitleBarInfo(hwnd, ref info) || (info.State[0] & (1 | 0x8000 | 0x10000)) != 0) throw new InvalidOperationException("Actual accessible native titlebar unavailable/disabled/offscreen.");
        return Rectangle.FromLTRB(info.Rect.Left, info.Rect.Top, info.Rect.Right, info.Rect.Bottom);
    }
    private static Point? FindVisibleCaptionPoint(IntPtr hwnd, int pid, Rectangle original)
    {
        Rectangle caption = Rectangle.Intersect(Caption(hwnd), original);
        if (caption.Width < 16 || caption.Height < 6) throw new InvalidOperationException("Native caption geometry too small.");
        int y = caption.Top + caption.Height / 2;
        foreach (double fraction in new[] { 0.4, 0.25, 0.5, 0.6, 0.75 })
        {
            var point = new Point(caption.Left + (int)(caption.Width * fraction), y);
            if (IsCaptionPoint(hwnd, pid, point, original)) return point;
        }
        return null;
    }
    private static bool IsCaptionPoint(IntPtr hwnd, int pid, Point point, Rectangle original)
    {
        if (point.X is < short.MinValue or > short.MaxValue || point.Y is < short.MinValue or > short.MaxValue
            || !original.Contains(point) || !Caption(hwnd).Contains(point)) return false;
        var hit = WindowFromPoint(new POINT { X = point.X, Y = point.Y });
        GetWindowThreadProcessId(hit, out uint hitPid);
        if (hit != hwnd || hitPid != pid) return false; // Never click a foreign/covered/client/child window.
        int packed = unchecked((int)((uint)(ushort)(short)point.X | ((uint)(ushort)(short)point.Y << 16)));
        if (SendMessageTimeoutW(hwnd, 0x84, UIntPtr.Zero, new IntPtr(packed), 3, 250, out var result) == IntPtr.Zero)
            throw new InvalidOperationException("Bounded WM_NCHITTEST failed/hung; no input.");
        return result.ToUInt64() == 2; // HTCAPTION only; never client, system menu, min/max/close or resize edges.
    }
    private static INPUT Mouse(int x, int y, uint flags) => new() { Type = 0, Data = new UNION { Mouse = new MOUSEINPUT { X = x, Y = y, Flags = flags } } };
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct TITLEBARINFO { public uint Size; public RECT Rect; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public uint[] State; }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public UNION Data; }
    [StructLayout(LayoutKind.Explicit)] private struct UNION { [FieldOffset(0)] public MOUSEINPUT Mouse; [FieldOffset(0)] public KEYBDINPUT Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public UIntPtr Extra; }
    private sealed class DesktopHandle : SafeHandleZeroOrMinusOneIsInvalid { public DesktopHandle() : base(true) { } protected override bool ReleaseHandle() => CloseDesktop(handle); }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] input, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rectangle);
    [DllImport("user32.dll")] private static extern bool GetTitleBarInfo(IntPtr hwnd, ref TITLEBARINFO info);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint message, UIntPtr wParam, IntPtr lParam, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hwnd, StringBuilder text, int maximum);
    [DllImport("user32.dll", SetLastError = true)] private static extern DesktopHandle OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(uint threadId);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern IntPtr GetProcessWindowStation();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformationW(IntPtr handle, int index, StringBuilder text, int length, out int needed);
}
