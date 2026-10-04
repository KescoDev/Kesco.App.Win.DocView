# DocView.Browser.Host

Windows x64 C# WPF native Chromium process, created only by the desktop browser
adapter. Owns CefSharp initialization, one browser and its native HWND. Uses
CefSharp.Wpf.HwndHost 152.0.100 without WinForms hosting or application XAML.
Depends on Browser.Contracts and CefSharp; never DataAccess or database credentials.
Main DocView owns the process/job/deadlines. Startup/shutdown native stalls remain
inside this process; job isolation is **not** Chromium sandbox. Runtime notices,
servicing, full airspace/DPI/focus matrix and production pages remain deployment/parity gates.
Actual runtime rendering and shutdown during a pending HTTP response pass B10 GUI.
See [ADR 0004](../../docs/adr/0004-chromium-adapter.md).

The shared-runtime stand publication uses an app-relative private .NET runtime.
CEF's older packaged subprocess apphost inherits process-local DOTNET_ROOT/X64
from the runtime this host already loaded, only with the package marker present.
No user/machine environment or registration changes; ordinary builds keep their
existing discovery. [Runtime contract](../../docs/adr/0010-private-application-runtime.md).
