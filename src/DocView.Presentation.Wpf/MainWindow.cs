using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Minimal startup checkpoint for the rewrite, before any archive workflow is migrated.</summary>
/// <remarks>
/// Created and owned by Program for the application lifetime. No document, database, network,
/// imaging or background operations are started. This shell makes no visual-parity claim:
/// the archive layout must be built and compared with legacy when the first use case is implemented.
/// </remarks>
internal sealed class MainWindow : Window
{
    /// <summary>Creates the temporary development status surface entirely in C#.</summary>
    internal MainWindow()
    {
        Title = "DocView — разработка";
        Width = 960;
        Height = 640;
        MinWidth = 640;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AutomationProperties.SetAutomationId(this, "DocView.MainWindow");

        var status = new TextBlock
        {
            Text = "DocView\nФункции архива ещё не перенесены.",
            FontSize = 24,
            Margin = new Thickness(32)
        };
        AutomationProperties.SetAutomationId(status, "DocView.MigrationStatus");
        Content = status;
    }
}
