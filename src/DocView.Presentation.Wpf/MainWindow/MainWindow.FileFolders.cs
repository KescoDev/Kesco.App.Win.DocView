using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private LocalFolderSession? externalFolder;
    private IncomingFolderKind externalFolderKind = IncomingFolderKind.SystemFolder;
    private DockPanel? externalListPanel;
    private TextBlock? externalFolderStatus;
    private bool externalFolderPaging;
    private bool externalFolderVisible;
    private IncrementalGrid59? externalPaging59;
    private long directorySelectionRevision;
    private Task directorySelectionTask = Task.CompletedTask;
    private bool selectingDirectory;
    private string? selectedExternalDirectory;
    internal TimeSpan DirectoryReadTimeout60 { get; set; } = TimeSpan.FromSeconds(40);
    internal Func<string, IncomingFolderKind, CancellationToken, Task<LocalFolderSession>>? DirectorySessionReader60 { get; set; }
    private Task OpenExternalDirectoryAsync(string path, IncomingFolderKind kind)
        => SelectExternalFolder60Async(path, kind, false);
    private Task SelectExternalFolder60Async(string path, IncomingFolderKind kind, bool forceRefresh)
    {
        if (kind == IncomingFolderKind.Scanner && !IsScannerDirectory(path)) return OpenScannerAsync(path);
        if (closing || nativeSaveBusy || externalOpening && !selectingDirectory) return Task.CompletedTask;
        if (!forceRefresh && !selectingDirectory && externalFolderVisible && workspace.IsExternalFile && externalFolder is { } current &&
            string.Equals(current.Directory, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;
        var previous = directorySelectionTask;
        string? previousDirectory = externalFolder?.Directory ?? selectedExternalDirectory;
        long revision = ++directorySelectionRevision;
        selectedExternalDirectory = Path.GetFullPath(path);
        externalOpenCancellation?.Cancel();
        directorySelectionTask = SelectExternalDirectoryAsync(Path.GetFullPath(path), kind, revision, previous, forceRefresh, previousDirectory);
        externalOpenTask = directorySelectionTask; return directorySelectionTask;
    }
    private async Task SelectExternalDirectoryAsync(string path, IncomingFolderKind kind, long revision, Task previous, bool forceRefresh, string? previousDirectory)
    {
        try { await previous; } catch (OperationCanceledException) { }
        catch (Exception error) { logger.LogDebug(error, "Previous folder selection drained"); }
        if (closing || revision != directorySelectionRevision) return;
        selectingDirectory = true;
        long refusal = workspace.NavigationRefusalVersion;
        try
        {
            if (forceRefresh && externalFolder is { } current && string.Equals(current.Directory,path,StringComparison.OrdinalIgnoreCase))
            {
                using var refresh = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token);
                refresh.CancelAfter(DirectoryReadTimeout60); externalOpenCancellation = refresh; externalOpening = true; UpdateState();
                try { await current.RefreshAsync(refresh.Token); refresh.Token.ThrowIfCancellationRequested(); UpdateFolderList(); }
                finally { if (ReferenceEquals(externalOpenCancellation,refresh)) externalOpenCancellation = null; externalOpening = false; }
            }
            else await OpenExternalDirectoryCoreAsync(path, kind);
        }
        catch (OperationCanceledException) when (revision != directorySelectionRevision || startupLifetime.IsCancellationRequested) { }
        // Только текущий владелец достигает этого обработчика. Его истечение срока является ошибкой этой
        // папки, тогда как вытесненное намерение или завершение выше никогда не должны очищать новые строки.
        catch (Exception error)
        {
            if (revision != directorySelectionRevision || closing) return;
            logger.LogWarning(error, "Selected folder unavailable {SourcePath}", path);
            if (!await workspace.PrepareNavigationAsync(startupLifetime.Token)) return;
            if (revision != directorySelectionRevision || closing) return;
            var old = externalFolder; externalFolder = null;
            if (old is not null) await old.DisposeAsync();
            externalFolderKind = kind; workspace.ShowExternalDirectory(path, []);
            ShowFolderList(); await ConfigureExternalProfileAsync(); externalGridRows.Clear();
            externalFileList!.ItemsSource = externalGridRows;
            externalFolderStatus!.Text = ExternalDirectoryCaption(path) + (error is OperationCanceledException
                ? " · Истекло время чтения папки. Используйте Обновить."
                : " · Папка недоступна. Используйте Обновить.");
        }
        finally
        {
            if (revision == directorySelectionRevision && workspace.NavigationRefusalVersion != refusal)
                selectedExternalDirectory = externalFolder?.Directory ?? previousDirectory;
            selectingDirectory = false; if (!closing) UpdateState();
        }
    }
    private async Task OpenExternalDirectoryCoreAsync(string path, IncomingFolderKind kind)
    {
        externalOpening = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token);
        cancellation.CancelAfter(DirectoryReadTimeout60); externalOpenCancellation = cancellation; UpdateState();
        LocalFolderSession? prepared = null;
        try
        {
            prepared = await PrepareLocalFolderAsync(path, kind, cancellation.Token);
            if (!await workspace.PrepareNavigationAsync(cancellation.Token)) return;
            cancellation.Token.ThrowIfCancellationRequested();
            var previous = externalFolder; externalFolder = null;
            if (previous is not null) await previous.DisposeAsync();
            externalFolder = prepared; prepared = null; externalFolderKind = kind;
            workspace.ShowExternalDirectory(path, externalFolder.Entries);
            ShowFolderList(); await ConfigureExternalProfileAsync(); UpdateFolderList();
            if (archiveViewer is not null) archiveViewer.Visibility = Visibility.Visible;
        }
        finally
        {
            if (prepared is not null) await prepared.DisposeAsync();
            externalOpening = false; externalOpenCancellation = null; UpdateState();
        }
    }
    private async Task<LocalFolderSession> PrepareLocalFolderAsync(string path, IncomingFolderKind kind, CancellationToken token)
    {
        if (DirectorySessionReader60 is { } reader) return await reader(path, kind, token);
        var access = new ExternalDirectoryAccess(Environment.ProcessPath!);
        var source = await access.OpenAsync(path, kind, token);
        LocalFolderSession? session = null;
        try
        {
            session = new(path, source, async action => await (await Dispatcher.InvokeAsync(action)), () =>
            {
                if (!closing && externalFolderVisible && !workspace.IsPreparingNavigation && ReferenceEquals(externalFolder, session) && workspace.IsExternalFile)
                { workspace.ShowExternalDirectory(session!.Directory, session.Entries); UpdateFolderList(); }
            });
            await session.RefreshAsync(token); return session;
        }
        catch { if (session is not null) await session.DisposeAsync(); else await source.DisposeAsync(); throw; }
    }
    private async Task EnsureExternalDirectoryAsync(string path, CancellationToken token)
    {
        string directory = Path.GetDirectoryName(path)!;
        if (externalFolder is not null && string.Equals(externalFolder.Directory, directory, StringComparison.OrdinalIgnoreCase))
        { await externalFolder.SelectFileAsync(Path.GetFileName(path), token); return; }
        var kind = IsScannerDirectory(directory) ? IncomingFolderKind.Scanner : IncomingFolderKind.SystemFolder;
        var prepared = await PrepareLocalFolderAsync(directory, kind, token);
        try { await prepared.SelectFileAsync(Path.GetFileName(path), token); }
        catch { await prepared.DisposeAsync(); throw; }
        var previous = externalFolder; externalFolder = null;
        if (previous is not null) await previous.DisposeAsync();
        externalFolder = prepared; externalFolderKind = kind;
        workspace.ShowExternalDirectory(directory, prepared.Entries);
    }
    private void ShowFolderList()
    {
        externalFolderVisible = true;
        externalFileList ??= CreateExternalFileList();
        if (externalListPanel is null)
        {
            externalListPanel = new();
            externalFileList.ContextMenu = new();
            externalFileList.ContextMenuOpening += (_, _) =>
            {
                var menu = externalFileList.ContextMenu;
                foreach (var item in menu.Items.Cast<object>().Where(item => item is not MenuItem { IsCheckable: true }).ToArray()) menu.Items.Remove(item);
                void Item(string caption, string id, Func<Task> action, bool enabled = true)
                {
                    var item = new MenuItem { Header = caption, IsEnabled = enabled };
                    AutomationProperties.SetAutomationId(item, id); item.Click += async (_, _) => await RunAsync(action); menu.Items.Add(item);
                }
                PopulateExternalFileMenu60(menu);
                Item("Повторить дозагрузку", "External.Files.More", () => { externalPaging59?.Retry(); return Task.CompletedTask; }, externalFolder?.HasMore == true && !externalFolderPaging);
                Item("Вверх", "External.Files.Up", () => externalFolder is { } folder && Path.GetDirectoryName(folder.Directory) is { } parent
                    ? OpenExternalDirectoryAsync(parent, externalFolderKind) : Task.CompletedTask, externalFolder is { } current && Path.GetDirectoryName(current.Directory) is { } above &&
                        (externalFolderKind != IncomingFolderKind.Scanner || IsScannerDirectory(above)));
            };
            externalPaging59 = new(externalFileList,
                () => !closing && !externalOpening && !externalFolderPaging && externalFolderVisible && externalFolder?.HasMore == true,
                () => externalFolder?.Entries.Count ?? 0, ReadNextExternalFilesAsync,
                error => logger.LogWarning(error, "External folder incremental read failed"));
            externalFolderStatus = new() { TextWrapping = TextWrapping.Wrap }; DockPanel.SetDock(externalFolderStatus, Dock.Bottom); externalListPanel.Children.Add(externalFolderStatus);
            externalListPanel.Children.Add(externalFileList);
            externalFileList.PreviewKeyDown += async (_, args) =>
            {
                if (args.Key != System.Windows.Input.Key.F5 || externalFolder is null && selectedExternalDirectory is null) return;
                args.Handled = true;
                try { await RefreshExternalDirectoryAsync(); }
                catch (OperationCanceledException) { }
                catch (Exception error) { logger.LogWarning(error, "External folder refresh failed"); }
            };
            externalListHost.Children.Add(externalListPanel);
        }
        externalListPanel.Visibility = Visibility.Visible; externalFileList.Visibility = Visibility.Visible; archiveList!.Visibility = Visibility.Collapsed;
    }
    private void UpdateFolderList()
    {
        if (externalFolder is not { } folder || externalFileList is null) return;
        updatingExternalSelection = true;
        try
        {
            var selected = externalFileList.SelectedItems.OfType<LocalFileNavigationNode>().Select(row => row.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (externalOpening) { selected.Clear(); if (externalFilePath is not null) selected.Add(externalFilePath); }
            var stableEntries = workspace.ExternalEntriesInDirectory(folder.Directory);
            var entries = externalFolderKind == IncomingFolderKind.Scanner ? stableEntries.Where(row => !row.IsDirectory).ToArray() : stableEntries;
            var sorted = SortExternalRows(entries);
            var retained = sorted.ToHashSet();
            for (int i=externalGridRows.Count-1;i>=0;i--) if (!retained.Contains(externalGridRows[i])) externalGridRows.RemoveAt(i);
            for (int i=0;i<sorted.Count;i++)
            { int old=externalGridRows.IndexOf(sorted[i]); if(old<0)externalGridRows.Insert(i,sorted[i]); else if(old!=i)externalGridRows.Move(old,i); }
            if (!ReferenceEquals(externalFileList.ItemsSource,externalGridRows)) externalFileList.ItemsSource=externalGridRows;
            foreach(var row in externalGridRows) if(selected.Contains(row.FullPath)&&!externalFileList.SelectedItems.Contains(row)) externalFileList.SelectedItems.Add(row);
            if (externalFolderStatus is not null) externalFolderStatus.Text = ExternalDirectoryCaption(folder.Directory) +
                (folder.Error.Length > 0 ? " · " + folder.Error : "") +
                (externalFolderKind == IncomingFolderKind.Scanner ? ScannerStatusFor(folder.Directory) : "");
        }
        finally { updatingExternalSelection = false; }
        externalPaging59?.Update((folder, folder.Sort));
    }
    private async Task ReadNextExternalFilesAsync()
    {
        if (externalFolderPaging || externalOpening || !externalFolderVisible || externalFolder is not { HasMore: true } folder) return;
        externalFolderPaging = true;
        try { await folder.NextAsync(startupLifetime.Token); }
        finally { externalFolderPaging = false; UpdateState(); }
    }
    private async Task DisconnectExternalDirectoryAsync(LocalFileNavigationNode root)
    {
        if (externalOpening || closing) return;
        bool active = externalFolder is { } folder && (string.Equals(folder.Directory, root.FullPath, StringComparison.OrdinalIgnoreCase) ||
            folder.Directory.StartsWith(root.FullPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        if (active)
        {
            if (!await CloseExternalFileAsync(startupLifetime.Token)) return;
            var previous = externalFolder; externalFolder = null;
            if (previous is not null) await previous.DisposeAsync();
        }
        workspace.DisconnectExternalDirectory(root);
        if (active && model.Folders.FirstOrDefault() is { } work) await workspace.SelectAsync(work);
    }
}
