# DocView.Presentation.Wpf

The .NET 10 Windows entry point is `Program.Main`; it owns `MainWindow` and the
WPF application lifetime. UI is constructed in C#, with no XAML or WinForms.
The current window only identifies the development build; archive features and
legacy visual parity are not implemented. No DB, file or network I/O is started.

This project references Application. Future commands call use cases through that
layer, with explicit loading, cancellation and error state. Other production
layers must not depend on Presentation. Use `tools/Invoke-DocViewUi.ps1` for
window-level smoke checks; use independent tests for presentation state and
application behavior when introduced.
