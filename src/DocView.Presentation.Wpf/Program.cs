using System.Windows;

namespace DocView.Presentation.Wpf;

/// <summary>Owns the WPF lifetime of the clean application skeleton; starts no legacy services.</summary>
/// <remarks>
/// This entry point currently creates only the development shell. Use cases and adapters
/// will be connected after their legacy contracts and required architectural decisions are verified.
/// </remarks>
internal static class Program
{
    [STAThread]
    private static int Main() => new System.Windows.Application().Run(new MainWindow());
}
