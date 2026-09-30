# DocView.Presentation.Wpf

The .NET 10 Windows entry point is `Program.Main`; it owns `MainWindow` and the
WPF application lifetime. UI is constructed in C#, with no XAML or WinForms.
The window contains a folder tree above the work list on the left and a metadata
card on the right. It supports refresh (F5), cancellation (Esc), page navigation,
busy/error states and asynchronous close. Images and write commands are not yet
implemented. Metadata selection does not mark the document read.

MainWindow invokes ArchiveViewModel in Presentation.Core, which calls Application.
Only Program composes SQL/simulation/logging implementations. The default is SQL
with Windows authentication; `--demo` explicitly selects synthetic in-memory data.
No automatic fallback hides database errors. Other product layers cannot depend
on WPF. MainWindow owns the model and drains logging on asynchronous shutdown.

UI checks: tools/Test-DocViewArchive.ps1, then -SqlStand. Presentation/application
tests run without WPF in DocView.Tests. See docs/features/workspace-browser.md
for legacy references, documented differences and unverified parity.
