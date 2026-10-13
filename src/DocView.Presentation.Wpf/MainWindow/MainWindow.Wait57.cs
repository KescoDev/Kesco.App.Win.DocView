using DocView.Application;
using System.Windows;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private DatabaseWaitCursor.PanelRegistration? listWait, externalListWait;
    private readonly List<IDisposable> listWaitBindings = [];
    private void InitializeListWait(FrameworkElement grid)
    {
        listWait = DatabaseWaitCursor.RegisterPanel(grid, "List");
        listWaitBindings.Add(listWait.Bind(workspace, "List")); listWaitBindings.Add(listWait.Bind(model, "List"));
        listWaitBindings.Add(listWait.Bind(workspace.Catalog, "List"));
        if (workspace.Search is { } search) listWaitBindings.Add(listWait.Bind(search, "List"));
        if (workspace.Shared is { } shared) listWaitBindings.Add(listWait.Bind(shared, "List"));
    }
    private void DisposeListWait()
    {
        foreach (var binding in listWaitBindings) binding.Dispose(); listWaitBindings.Clear();
        externalListWait?.Dispose(); listWait?.Dispose();
    }
}
