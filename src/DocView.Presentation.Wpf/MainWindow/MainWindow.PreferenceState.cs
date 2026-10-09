namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    /// <summary>Read-only B19 status for owned preference views; no new functional MainWindow methods.</summary>
    internal bool LocalProfileWritesEnabled => display.CanPersist;
}
