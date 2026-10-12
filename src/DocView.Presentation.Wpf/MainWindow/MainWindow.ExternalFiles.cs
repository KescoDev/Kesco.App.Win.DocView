using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Grid externalViewerHost = new();
    private readonly Grid externalListHost = new();
    private FrameworkElement? archiveViewer, archiveList;
    private DockPanel? externalViewer;
    private DataGrid? externalFileList;
    private DocumentEditorViewModel? externalEditor;
    private DocumentEditorSurface? externalEditorSurface;
    private string? externalFilePath;
    private bool externalOpening, updatingExternalSelection;
    private Task externalOpenTask = Task.CompletedTask;
    private CancellationTokenSource? externalOpenCancellation;

    private FrameworkElement WrapExternalViewer(FrameworkElement viewer)
    { archiveViewer = viewer; externalViewerHost.Children.Add(viewer); return externalViewerHost; }
    private FrameworkElement WrapExternalList(FrameworkElement list)
    { archiveList = list; externalListHost.Children.Add(list); return externalListHost; }
    private async Task PickExternalFileAsync()
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Title = "Открыть файл", CheckFileExists = true,
            Filter = "Изображения и PDF|*.tif;*.tiff;*.pdf;*.jpg;*.jpeg;*.png;*.bmp|Все файлы|*.*" };
        if (picker.ShowDialog(this) == true) await OpenExternalFileAsync(picker.FileName, startupLifetime.Token);
    }

    private Task OpenExternalFileAsync(string path, CancellationToken token)
    {
        if (closing || externalOpening || nativeSaveBusy) throw new LegacyLaunchException("LaunchFileBusy");
        externalOpenTask = OpenExternalFileCoreAsync(path, token);
        return externalOpenTask;
    }
    private async Task OpenExternalFileCoreAsync(string path, CancellationToken token)
    {
        if (closing || externalOpening || nativeSaveBusy) throw new LegacyLaunchException("LaunchFileBusy");
        if (editingResources is not DocumentEditingRuntime runtime) throw new LegacyLaunchException("LaunchFileEditorUnavailable");
        if (!Path.IsPathFullyQualified(path)) throw new LegacyLaunchException("LaunchFilePathInvalid");
        path = Path.GetFullPath(path);
        workspace.ValidateExternalFileNavigation(path);
        if (string.Equals(path, externalFilePath, StringComparison.OrdinalIgnoreCase) && externalEditor is { IsClosed: false })
        { workspace.ShowExternalFile(path); externalEditorSurface?.Focus(); return; }
        externalOpening = true;
        DocumentEditorViewModel? prepared = null; DocumentEditorSurface? visual = null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token, startupLifetime.Token);
        externalOpenCancellation = limit;
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        UpdateState();
        using var operation = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "ExternalFile.Open" });
        try
        {
            // Failures in preparation leave the currently visible archive/file context intact.
            prepared = await runtime.OpenLocalFileAsync(path, this, limit.Token);
            visual = runtime.CreateEmbeddedSurface(prepared);
            if (!await workspace.PrepareNavigationAsync(limit.Token)) return;
            limit.Token.ThrowIfCancellationRequested();
            if (closing) return;
            await EnsureExternalDirectoryAsync(path, limit.Token);
            var panel = new DockPanel();
            var caption = new TextBox { Text = path, IsReadOnly = true, BorderThickness = new Thickness(0),
                ToolTip = path, Padding = new Thickness(4), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            AutomationProperties.SetAutomationId(caption, "External.FilePath"); DockPanel.SetDock(caption, Dock.Top); panel.Children.Add(caption);
            panel.Children.Add(visual);
            var selected = workspace.ShowExternalFile(path);
            externalFileList ??= CreateExternalFileList();
            updatingExternalSelection = true;
            try { externalFileList.ItemsSource = workspace.ExternalFilesInDirectory(path); externalFileList.SelectedItem = selected; }
            finally { updatingExternalSelection = false; }
            externalViewer = panel; externalEditor = prepared; externalEditorSurface = visual; externalFilePath = path;
            prepared = null; visual = null;
            externalViewerHost.Children.Add(panel); archiveViewer!.Visibility = Visibility.Collapsed;
            ShowFolderList(); UpdateFolderList();
            externalFileList.Visibility = Visibility.Visible; archiveList!.Visibility = Visibility.Collapsed;
            logger.LogInformation("External file editor opened {Outcome} {SourcePath}", "Opened", path);
            UpdateState();
        }
        catch (OperationCanceledException)
        { logger.LogInformation("External file opening cancelled {SourcePath}", path); throw; }
        catch (Exception error)
        { logger.LogWarning(error, "External file opening failed {SourcePath} {ExceptionType} {HResult}", path, error.GetType().Name, error.HResult); throw; }
        finally
        {
            try { if (visual is not null) await visual.DisposeAsync(); }
            finally
            {
                try { if (prepared is not null) await prepared.DisposeAsync(); }
                finally { externalOpening = false; externalOpenCancellation = null; UpdateState(); }
            }
        }
    }
    private DataGrid CreateExternalFileList()
    {
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single };
        grid.Columns.Add(new DataGridTextColumn { Header = "Файл", Binding = new System.Windows.Data.Binding(nameof(LocalFileNavigationNode.Caption)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Полный путь", Binding = new System.Windows.Data.Binding(nameof(LocalFileNavigationNode.FullPath)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Размер", Binding = new System.Windows.Data.Binding("File.Length") });
        grid.Columns.Add(new DataGridTextColumn { Header = "Дата", Binding = new System.Windows.Data.Binding("File.DisplayDate") { StringFormat = "dd.MM.yyyy HH:mm" } });
        grid.CanUserAddRows = false; grid.CanUserDeleteRows = false; grid.EnableRowVirtualization = true;
        AutomationProperties.SetAutomationId(grid, "External.Files");
        grid.SelectionChanged += async (_, _) =>
        {
            if (updatingExternalSelection || externalOpening || grid.SelectedItem is not LocalFileNavigationNode node) return;
            if (node.IsDirectory) { await RunAsync(() => OpenExternalDirectoryAsync(node.FullPath, externalFolderKind)); return; }
            await RunAsync(() => OpenExternalFileAsync(node.FullPath, startupLifetime.Token));
            if (externalFilePath is not null)
            {
                updatingExternalSelection = true;
                try { grid.SelectedItem = externalFolder?.Entries.FirstOrDefault(n => string.Equals(n.FullPath, externalFilePath, StringComparison.OrdinalIgnoreCase)); }
                finally { updatingExternalSelection = false; }
            }
        };
        return grid;
    }
    private async Task<bool> PrepareMainContentNavigationAsync(CancellationToken token)
    {
        if (nativeSaveBusy) return false;
        if (contentSurface?.InlineEditor is { } archived && !await archived.PrepareNavigationAsync(token)) return false;
        return await CloseExternalFileAsync(token);
    }
    private async Task<bool> CloseExternalFileAsync(CancellationToken token)
    {
        if (externalEditor is not { } editor)
        {
            externalFolderVisible = false;
            if (externalListPanel is not null) externalListPanel.Visibility = Visibility.Collapsed;
            if (archiveList is not null) archiveList.Visibility = Visibility.Visible;
            return true;
        }
        if (!fatalShutdown && !await editor.PrepareLeaveAsync(EditingLeaveReason.Navigation, token)) return false;
        if (externalEditorSurface is { } visual) await visual.DisposeAsync();
        await editor.DisposeAsync();
        externalFolderVisible = false;
        if (externalViewer is not null) externalViewerHost.Children.Remove(externalViewer);
        if (externalFileList is not null) externalFileList.Visibility = Visibility.Collapsed;
        if (externalListPanel is not null) externalListPanel.Visibility = Visibility.Collapsed;
        if (archiveViewer is not null) archiveViewer.Visibility = Visibility.Visible;
        if (archiveList is not null) archiveList.Visibility = Visibility.Visible;
        externalEditor = null; externalEditorSurface = null; externalViewer = null; externalFilePath = null;
        workspace.ClearExternalFileSelection(); return true;
    }
}
