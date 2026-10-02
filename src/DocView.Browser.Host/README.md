# DocView.Browser.Host

Windows x64 C# WPF native Chromium process, created only by the desktop browser
adapter. Owns CefSharp initialization, one browser and its native HWND. Uses
CefSharp.Wpf.HwndHost 152.0.100 without WinForms hosting or application XAML.
Depends on Browser.Contracts and CefSharp; never DataAccess or database credentials.
Main DocView owns the process/job/deadlines. Startup/shutdown native stalls remain
inside this process; job isolation is **not** Chromium sandbox. Runtime notices,
servicing, airspace/DPI/focus and production pages remain pending B10 validation.
See [ADR 0004](../../docs/adr/0004-chromium-adapter.md).
