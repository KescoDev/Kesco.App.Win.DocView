using System.Runtime.InteropServices;
using CefSharp;
using CefSharp.Handler;
using CefSharp.Enums;
using CefSharp.Structs;

namespace DocView.Browser.Host;

/// <summary>Только курсор принадлежащего владельцу браузера отражает общее состояние ожидания приложения.</summary>
internal sealed class NativeWaitDisplayHandler : DisplayHandler
{
    private int waiting;
    internal void SetWaiting(bool value)
    {
        Volatile.Write(ref waiting, value ? 1 : 0);
        SetCursor(LoadCursorW(IntPtr.Zero, new IntPtr(value ? 32514 : 32512)));
    }
    protected override bool OnCursorChange(IWebBrowser chromiumWebBrowser, IBrowser browser, IntPtr cursor, CursorType type, CursorInfo customCursorInfo)
    {
        if (Volatile.Read(ref waiting) == 0) return false;
        SetCursor(LoadCursorW(IntPtr.Zero, new IntPtr(32514))); return true;
    }
    [DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);
}
