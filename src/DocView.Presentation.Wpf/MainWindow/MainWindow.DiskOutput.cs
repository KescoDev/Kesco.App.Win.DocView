using System.Windows;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Func<Window, LocalImageOutputWindow>? localOutputFactory;
    private LocalImageOutputWindow? localOutputWindow;
    private Task OpenLocalOutputAsync()
    {
        if (closing || localOutputFactory is null) return Task.CompletedTask;
        if (localOutputWindow is { } current) { current.Activate(); return Task.CompletedTask; }
        var window = localOutputFactory(this); localOutputWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(localOutputWindow, window)) localOutputWindow = null; };
        window.Show(); return Task.CompletedTask;
    }
}
