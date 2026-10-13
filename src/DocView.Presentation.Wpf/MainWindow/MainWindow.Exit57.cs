namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private bool explicitExit, systemEnding;
    internal void RequestExit() { Dispatcher.VerifyAccess(); explicitExit = true; Close(); }
    internal void RequestSystemExit() { Dispatcher.VerifyAccess(); systemEnding = true; Close(); }
}
