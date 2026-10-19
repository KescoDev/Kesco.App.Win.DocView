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
    // Injectable I/O boundary for finite directory-read regressions; normal hosts use isolated access below.
    internal Func<string, CancellationToken, Task<ExternalDirectoryTreeSnapshot>>? ScannerDirectoryReader60 { get; set; }
    private Task<ExternalDirectoryTreeSnapshot> ReadScannerDirectories60Async(string path, ExternalDirectoryAccess access, CancellationToken token)
        => ScannerDirectoryReader60 is { } reader ? reader(path, token) :
            new ExternalDirectoryTreeReader(access.OpenAsync, (_, error) => logger.LogWarning(error, "Scanner metadata subtree unavailable"))
                .ReadAsync(path, IncomingFolderKind.Scanner, token);
    private long scannerReadRevision;
    private readonly Dictionary<string, ScannerTreeWatchSession> scannerWatches = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> scannerRoots = [];
    private readonly Dictionary<string,string> scannerStatuses = new(StringComparer.OrdinalIgnoreCase);
    private async Task DisposeScannerWatchesAsync()
    {
        var owned = scannerWatches.Values.ToArray(); scannerWatches.Clear();
        foreach (var watch in owned) await watch.DisposeAsync();
    }
    private Task OpenScannersAsync(IReadOnlyList<string> paths, bool selectFiles = true)
    {
        if (closing) return Task.CompletedTask;
        scannerReadCancellation?.Cancel();
        var previous = scannerReadTask; long revision = ++scannerReadRevision;
        scannerReadTask = ReadScannersAsync(paths, revision, previous, selectFiles); return scannerReadTask;
    }
    private async Task ReadScannersAsync(IReadOnlyList<string> paths, long revision, Task previous, bool selectFiles)
    {
        try { await previous; } catch (Exception error) { logger.LogDebug(error,"Previous scanner enumeration drained"); }
        if (closing || revision != scannerReadRevision || selectFiles && !await workspace.PrepareNavigationAsync(startupLifetime.Token)) return;
        scannerRoots = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        workspace.ConfigureScannerRoots(scannerRoots);
        using var total = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token);
        total.CancelAfter(TimeSpan.FromMinutes(5));
        foreach (var path in scannerWatches.Keys.Where(path => !scannerRoots.Contains(path,StringComparer.OrdinalIgnoreCase)).ToArray())
        { var watch = scannerWatches[path]; scannerWatches.Remove(path); await watch.DisposeAsync(); }
        foreach (var path in scannerRoots)
        {
            if (closing || revision != scannerReadRevision) return;
            total.Token.ThrowIfCancellationRequested();
            await ReadScannerAsync(path, revision, Task.CompletedTask, selectFiles:false, total.Token);
        }
        if (closing || revision != scannerReadRevision) return;
        // Несколько настроенных источников сохраняют отдельные идентификаторы папок. Пользователь выбирает один.
        if (selectFiles && scannerRoots.Count == 1)
            await OpenExternalDirectoryAsync(scannerRoots[0], IncomingFolderKind.Scanner);
    }

    private string? ScannerRootFor(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string normalized = Path.GetFullPath(path);
        return scannerRoots.Concat(scannerRoot is { } active ? [active] : [])
            .Where(root => string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(root => root.Length).FirstOrDefault();
    }
    private bool IsScannerDirectory(string path) => ScannerRootFor(path) is not null;
    private string ScannerStatusFor(string path) => ScannerRootFor(path) is { } root ? scannerStatuses.GetValueOrDefault(root, "") : "";

    private string ExternalDirectoryCaption(string path) => externalFolderKind == IncomingFolderKind.Scanner && ScannerRootFor(path) is { } root
        ? (workspace.Folders.OfType<ExternalNavigationNode>().FirstOrDefault(node => string.Equals(node.ScannerPath,root,StringComparison.OrdinalIgnoreCase))?.Caption ?? "Сканер") +
            (string.Equals(root, path, StringComparison.OrdinalIgnoreCase) ? "" : " · " + Path.GetRelativePath(root, path))
        : path;

    private async Task RefreshExternalDirectoryAsync()
    {
        if (externalFolderKind == IncomingFolderKind.Scanner && ScannerRootFor(externalFolder?.Directory ?? selectedExternalDirectory ?? scannerRoot ?? "") is { } root)
            await OpenScannerAsync(root);
        else if (externalFolder is { } folder) await folder.RefreshAsync(startupLifetime.Token);
        externalPaging59?.Retry();
    }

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
        if (!IsScannerDirectory(path)) return;
        var access = new ExternalDirectoryAccess(Environment.ProcessPath!);
        var snapshot = await ReadScannerDirectories60Async(path, access, token);
        token.ThrowIfCancellationRequested();
        if (closing || !IsScannerDirectory(path)) return;
        InstallScannerSnapshot60(snapshot, replaceRoot: false);
        await DiscardRemovedScannerSelectionAsync(snapshot);
        if (!snapshot.Complete && ScannerRootFor(path) is { } ownerRoot) scannerStatuses[ownerRoot] = $" · Перечисление неполное: недоступно каталогов — {snapshot.UnavailableDirectories.Length}";
        if (workspace.IsExternalFile && externalFolderKind == IncomingFolderKind.Scanner) UpdateFolderList();
    }

    private async Task ReadScannerAsync(string path, long revision, Task previous, bool selectFiles = true, CancellationToken parent = default)
    {
        // Наблюдаем завершение прежнего владельца и ожидаем его операции до запуска следующего изолированного чтения.
        try { await previous; } catch (Exception error) { logger.LogDebug(error, "Previous scanner enumeration drained"); }
        if (closing || revision != scannerReadRevision) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token, parent);
        using var route = listWait?.Route();
        cancellation.CancelAfter(TimeSpan.FromMinutes(5)); scannerReadCancellation = cancellation;
        try
        {
            listWait?.SetLoading(true);
            if (selectFiles && !await workspace.PrepareNavigationAsync(cancellation.Token)) return;
            if (scannerWatches.Remove(path, out var previousWatch)) await previousWatch.DisposeAsync();
            var rootNode = workspace.Folders.OfType<ExternalNavigationNode>().Single(node=>node.Kind==LegacyWorkspaceContext.Scaner &&
                (node.ScannerPath is null || string.Equals(node.ScannerPath,path,StringComparison.OrdinalIgnoreCase)));
            rootNode.MarkIncomplete();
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
            var snapshot = await ReadScannerDirectories60Async(path, access, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (closing || revision != scannerReadRevision) return;
            InstallScannerSnapshot60(snapshot);
            if (await DiscardRemovedScannerSelectionAsync(snapshot)) selectFiles = false;
            scannerRoot = path;
            scannerEnumerationStatus = snapshot.Complete ? "" : $" · Перечисление неполное: недоступно каталогов — {snapshot.UnavailableDirectories.Length}";
            if (preparedWatch is null) scannerEnumerationStatus += " · Наблюдение недоступно; используйте Обновить";
            scannerStatuses[path] = scannerEnumerationStatus;
            if (selectFiles && !snapshot.Directories.Any(directory=>string.Equals(directory.Path,path,StringComparison.OrdinalIgnoreCase)))
            {
                if (externalFolder is { } oldFolder) { externalFolder = null; await oldFolder.DisposeAsync(); }
                workspace.ShowExternalDirectory(path,[]); externalFolderKind = IncomingFolderKind.Scanner;
                updatingExternalSelection = true;
                try { externalGridRows.Clear(); ShowFolderList(); await ConfigureExternalProfileAsync(); externalFileList!.ItemsSource = externalGridRows; }
                finally { updatingExternalSelection = false; }
                externalFolderStatus!.Text = "Сканер" + scannerEnumerationStatus; UpdateState(); return;
            }
            // Сохраняем выбранного потомка при F5; явный новый корень выбирает собственные файлы.
            string selected = externalFolderKind == IncomingFolderKind.Scanner && externalFolder is { } folder &&
                (string.Equals(folder.Directory,path,StringComparison.OrdinalIgnoreCase) || folder.Directory.StartsWith(path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                ? folder.Directory : path;
            if (selectFiles) await SelectExternalFolder60Async(selected, IncomingFolderKind.Scanner, true);
            if (preparedWatch is { } readyWatch) scannerWatches[path] = readyWatch;
            var watcher = preparedWatch; preparedWatch = null;
            watcher?.Start(async (changedPath, token) =>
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
                        rootNode.MarkIncomplete();
                        scannerEnumerationStatus = " · Перечисление неполное; используйте Обновить";
                        scannerStatuses[path] = scannerEnumerationStatus;
                        if (workspace.IsExternalFile && externalFolderKind == IncomingFolderKind.Scanner) UpdateFolderList();
                    }
                }));
            });
            }
            finally { if (preparedWatch is not null) await preparedWatch.DisposeAsync(); }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { scannerEnumerationStatus = " · Перечисление отменено; используйте Обновить"; scannerStatuses[path] = scannerEnumerationStatus; if(externalFolderKind==IncomingFolderKind.Scanner)UpdateFolderList(); }
        finally { if (ReferenceEquals(scannerReadCancellation, cancellation)) { scannerReadCancellation = null; listWait?.SetLoading(workspace.IsBusy || workspace.IsCardBusy); } }
    }
    private async Task<bool> DiscardRemovedScannerSelectionAsync(ExternalDirectoryTreeSnapshot snapshot)
    {
        if (externalFolderKind != IncomingFolderKind.Scanner || externalFolder is not { } folder ||
            !(string.Equals(folder.Directory,snapshot.Root,StringComparison.OrdinalIgnoreCase) ||
                folder.Directory.StartsWith(snapshot.Root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) ||
            snapshot.Directories.Any(directory => string.Equals(directory.Path,folder.Directory,StringComparison.OrdinalIgnoreCase)) ||
            snapshot.UnavailableDirectories.Any(path => string.Equals(path,folder.Directory,StringComparison.OrdinalIgnoreCase) ||
                folder.Directory.StartsWith(path.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))) return false;
        string caption = ExternalDirectoryCaption(folder.Directory);
        await CloseExternalFileAsync(startupLifetime.Token);
        externalFolder = null; await folder.DisposeAsync();
        externalGridRows.Clear();
        if (externalFolderStatus is not null) externalFolderStatus.Text = caption + " · Папка удалена. Выберите другую папку.";
        UpdateState(); return true;
    }

    private void InstallScannerSnapshot60(ExternalDirectoryTreeSnapshot snapshot, bool replaceRoot = true)
    {
        // Удаление выбранного TreeViewItem может выбрать родителя. Это согласование,
        // а не новое намерение выбора папки пользователем; оно не должно конкурировать с очисткой выбранной папки.
        bool previous = restoringTreeSelection;
        restoringTreeSelection = true;
        try { workspace.InstallScannerTree(snapshot, replaceRoot); }
        finally { restoringTreeSelection = previous; }
    }
}
