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
    private Button? moreExternalFiles;
    private bool externalFolderVisible;
    private Task OpenExternalDirectoryAsync(string path, IncomingFolderKind kind)
    {
        if (closing || externalOpening || nativeSaveBusy) return Task.CompletedTask;
        if (externalFolderVisible && workspace.IsExternalFile && externalFolder is { } current &&
            string.Equals(current.Directory, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;
        externalOpenTask = OpenExternalDirectoryCoreAsync(Path.GetFullPath(path), kind); return externalOpenTask;
    }
    private async Task OpenExternalDirectoryCoreAsync(string path, IncomingFolderKind kind)
    {
        externalOpening = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token);
        cancellation.CancelAfter(TimeSpan.FromSeconds(40)); externalOpenCancellation = cancellation; UpdateState();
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
            ShowFolderList(); UpdateFolderList();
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
        var access = new ExternalDirectoryAccess(Environment.ProcessPath!);
        var source = await Task.Run(() => access.Open(path, kind));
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
        var prepared = await PrepareLocalFolderAsync(directory, IncomingFolderKind.SystemFolder, token);
        try { await prepared.SelectFileAsync(Path.GetFileName(path), token); }
        catch { await prepared.DisposeAsync(); throw; }
        var previous = externalFolder; externalFolder = null;
        if (previous is not null) await previous.DisposeAsync();
        externalFolder = prepared; externalFolderKind = IncomingFolderKind.SystemFolder;
        workspace.ShowExternalDirectory(directory, prepared.Entries);
    }
    private void ShowFolderList()
    {
        externalFolderVisible = true;
        externalFileList ??= CreateExternalFileList();
        if (externalListPanel is null)
        {
            externalListPanel = new(); var commands = new WrapPanel();
            var refresh = FeatureVisuals.Button("Обновить (F5)", "External.Files.Refresh", () => externalFolder?.RefreshAsync(startupLifetime.Token) ?? Task.CompletedTask);
            moreExternalFiles = FeatureVisuals.Button("Следующие файлы и папки", "External.Files.More", () => externalFolder?.NextAsync(startupLifetime.Token) ?? Task.CompletedTask);
            var up = FeatureVisuals.Button("Вверх", "External.Files.Up", () => externalFolder is { } folder && Path.GetDirectoryName(folder.Directory) is { } parent
                ? OpenExternalDirectoryAsync(parent, externalFolderKind) : Task.CompletedTask);
            commands.Children.Add(up); commands.Children.Add(refresh); commands.Children.Add(moreExternalFiles);
            DockPanel.SetDock(commands, Dock.Top); externalListPanel.Children.Add(commands);
            externalFolderStatus = new() { TextWrapping = TextWrapping.Wrap }; DockPanel.SetDock(externalFolderStatus, Dock.Bottom); externalListPanel.Children.Add(externalFolderStatus);
            externalListPanel.Children.Add(externalFileList);
            externalFileList.PreviewKeyDown += async (_, args) =>
            {
                if (args.Key != System.Windows.Input.Key.F5 || externalFolder is null) return;
                args.Handled = true;
                try { await externalFolder.RefreshAsync(startupLifetime.Token); }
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
            externalFileList.ItemsSource = folder.Entries;
            externalFileList.SelectedItem = folder.Entries.FirstOrDefault(row => string.Equals(row.FullPath, externalFilePath, StringComparison.OrdinalIgnoreCase));
            if (externalFolderStatus is not null) externalFolderStatus.Text = folder.Directory + (folder.Error.Length > 0 ? " · " + folder.Error : "");
            if (moreExternalFiles is not null) moreExternalFiles.IsEnabled = folder.HasMore;
        }
        finally { updatingExternalSelection = false; }
    }
}
