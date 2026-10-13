using System.IO;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private string? scannerRoot;
    private string scannerEnumerationStatus = "";
    private CancellationTokenSource? scannerReadCancellation;
    private Task scannerReadTask = Task.CompletedTask;
    private long scannerReadRevision;
    private ScannerTreeWatchSession? scannerWatch;

    private bool IsScannerDirectory(string path) => scannerRoot is { } root &&
        (string.Equals(Path.GetFullPath(path), root, StringComparison.OrdinalIgnoreCase) ||
         Path.GetFullPath(path).StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    private string ExternalDirectoryCaption(string path) => externalFolderKind == IncomingFolderKind.Scanner && scannerRoot is { } root
        ? "Сканер" + (string.Equals(root, path, StringComparison.OrdinalIgnoreCase) ? "" : " · " + Path.GetRelativePath(root, path))
        : path;

    private Task RefreshExternalDirectoryAsync() => externalFolderKind == IncomingFolderKind.Scanner && scannerRoot is { } root
        ? OpenScannerAsync(root) : externalFolder?.RefreshAsync(startupLifetime.Token) ?? Task.CompletedTask;

    private Task OpenScannerAsync(string path)
    {
        if (closing) return Task.CompletedTask;
        scannerReadCancellation?.Cancel();
        var previous = scannerReadTask;
        long revision = ++scannerReadRevision;
        scannerReadTask = ReadScannerAsync(Path.GetFullPath(path), revision, previous);
        return scannerReadTask;
    }
    private async Task RefreshScannerSubtreeAsync(string path, CancellationToken token)
    {
        using var route = listWait?.Route();
        var owner = scannerRoot; long revision = scannerReadRevision;
        if (!IsScannerDirectory(path)) return;
        var access = new ExternalDirectoryAccess(Environment.ProcessPath!);
        var snapshot = await new ExternalDirectoryTreeReader(access.OpenAsync,(_,error)=>logger.LogWarning(error,"Scanner metadata subtree unavailable")).ReadAsync(path, IncomingFolderKind.Scanner, token);
        token.ThrowIfCancellationRequested();
        if (closing || owner != scannerRoot || revision != scannerReadRevision) return;
        workspace.InstallScannerTree(snapshot, replaceRoot: false);
        if (!snapshot.Complete) scannerEnumerationStatus = $" · Перечисление неполное: недоступно каталогов — {snapshot.UnavailableDirectories.Length}";
        if (workspace.IsExternalFile && externalFolderKind == IncomingFolderKind.Scanner) UpdateFolderList();
    }

    private async Task ReadScannerAsync(string path, long revision, Task previous)
    {
        // Observe and drain the previous owner before starting another isolated reader.
        try { await previous; } catch (Exception error) { logger.LogDebug(error, "Previous scanner enumeration drained"); }
        if (closing || revision != scannerReadRevision) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token);
        using var route = listWait?.Route();
        cancellation.CancelAfter(TimeSpan.FromMinutes(5)); scannerReadCancellation = cancellation;
        try
        {
            listWait?.SetLoading(true);
            if (!await workspace.PrepareNavigationAsync(cancellation.Token)) return;
            if (scannerWatch is { } previousWatch) { scannerWatch = null; await previousWatch.DisposeAsync(); }
            workspace.Folders.OfType<ExternalNavigationNode>().Single(node=>node.Kind==LegacyWorkspaceContext.Scaner).MarkIncomplete();
            var access = new ExternalDirectoryAccess(Environment.ProcessPath!);
            ScannerTreeWatchSession? preparedWatch = null;
            try
            {
                preparedWatch = new(path, await access.OpenScannerWatchAsync(path,cancellation.Token));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or DeliveryRefusalException)
            { logger.LogWarning(error,"Scanner metadata watcher unavailable"); }
            try
            {
            var snapshot = await new ExternalDirectoryTreeReader(access.OpenAsync,(_,error)=>logger.LogWarning(error,"Scanner metadata subtree unavailable")).ReadAsync(path, IncomingFolderKind.Scanner, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (closing || revision != scannerReadRevision) return;
            workspace.InstallScannerTree(snapshot);
            scannerRoot = path;
            scannerEnumerationStatus = snapshot.Complete ? "" : $" · Перечисление неполное: недоступно каталогов — {snapshot.UnavailableDirectories.Length}";
            if (preparedWatch is null) scannerEnumerationStatus += " · Наблюдение недоступно; используйте Обновить";
            if (!snapshot.Directories.Any(directory=>string.Equals(directory.Path,path,StringComparison.OrdinalIgnoreCase)))
            {
                if (externalFolder is { } oldFolder) { externalFolder = null; await oldFolder.DisposeAsync(); }
                workspace.ShowExternalDirectory(path,[]); externalFolderKind = IncomingFolderKind.Scanner;
                updatingExternalSelection = true;
                try { externalGridRows.Clear(); ShowFolderList(); externalFileList!.ItemsSource = externalGridRows; }
                finally { updatingExternalSelection = false; }
                externalFolderStatus!.Text = "Сканер" + scannerEnumerationStatus; UpdateState(); return;
            }
            // Retain the selected descendant on F5; an explicit new root selects its own files.
            string selected = externalFolderKind == IncomingFolderKind.Scanner && externalFolder is { } folder && IsScannerDirectory(folder.Directory)
                ? folder.Directory : path;
            await OpenExternalDirectoryCoreAsync(selected, IncomingFolderKind.Scanner);
            scannerWatch = preparedWatch; preparedWatch = null;
            scannerWatch?.Start(async (changedPath, token) =>
            {
                await (await Dispatcher.InvokeAsync(async () =>
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token,startupLifetime.Token);
                    deadline.CancelAfter(TimeSpan.FromMinutes(5));
                    try { await RefreshScannerSubtreeAsync(changedPath,deadline.Token); }
                    catch(OperationCanceledException) when(token.IsCancellationRequested || startupLifetime.IsCancellationRequested) { }
                    catch(Exception error)
                    {
                        logger.LogWarning(error,"Scanner subtree metadata refresh failed");
                        workspace.Folders.OfType<ExternalNavigationNode>().Single(node=>node.Kind==LegacyWorkspaceContext.Scaner).MarkIncomplete();
                        scannerEnumerationStatus = " · Перечисление неполное; используйте Обновить";
                        if (workspace.IsExternalFile && externalFolderKind == IncomingFolderKind.Scanner) UpdateFolderList();
                    }
                }));
            });
            }
            finally { if (preparedWatch is not null) await preparedWatch.DisposeAsync(); }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { scannerEnumerationStatus = " · Перечисление отменено; используйте Обновить"; if(externalFolderKind==IncomingFolderKind.Scanner)UpdateFolderList(); }
        finally { if (ReferenceEquals(scannerReadCancellation, cancellation)) { scannerReadCancellation = null; listWait?.SetLoading(workspace.IsBusy || workspace.IsCardBusy); } }
    }
}
