using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private bool initializingWorkspace = true;
    private Task? workspaceStartup;
    private readonly CancellationTokenSource startupLifetime = new();

    /// <summary>Owns the initial preferences/navigation reads before commands can capture a coherent workspace.</summary>
    /// <remarks>Loaded awaits the same task and shutdown joins it after cancelling/draining its child owners.
    /// Readiness is released even after a failed dependency so existing refresh/error recovery remains available.
    /// Catalog/read controllers retain their own cancellation/deadline contracts; no worker timeout is widened.</remarks>
    private Task StartWorkspaceAsync() => workspaceStartup ??= InitializeWorkspaceCoreAsync();

    private async Task InitializeWorkspaceCoreAsync()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await RunAsync(async () =>
            {
                await InitializeDisplayAsync(startupLifetime.Token);
                if (closing) return;
                if (language is not null) await language.ReloadAsync();
                if (closing) return;
                await workspace.Catalog.InitializeSessionAsync();
                if (closing) return;
                await InitializeOperatorPreferencesAsync();
                if (closing) return;
                if (model.ReadMarks is { } reads) await reads.InitializeAsync();
                if (closing) return;
                await model.RefreshAsync();
                if (closing) return;
                await workspace.Catalog.LoadPinnedAsync();
                if (closing) return;
                archiveLoaded = true;
                ShowStartupNews();
                if (webSelections is not null) await webSelections.StartAsync();
                if (closing) return;
                subscriptions?.RequestReconciliation();
                if (notificationSource is not null) notificationReceiver = ReceiveNotificationsAsync();
                if (closing) return;
                await OpenUdcCallbackAsync();
                if (closing) return;
                // Populate scanner folders before expansion; do not replace the current document/file list.
                try
                {
                    if (featureEntries?.ResolveScannerFolders is { } scanners)
                        await OpenScannersAsync(await scanners(startupLifetime.Token), selectFiles: false);
                    else if (featureEntries?.ResolveScannerFolder is { } scanner)
                        await OpenScannersAsync([await scanner(startupLifetime.Token)], selectFiles: false);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                { logger.LogWarning(error, "Scanner folder initialization failed; explicit retry remains available"); }
            });
        }
        finally
        {
            initializingWorkspace = false;
            launches?.MarkReady();
            logger.LogInformation("Workspace initialization finished in {ElapsedMs} ms; ready {Ready}; closing {Closing}",
                watch.ElapsedMilliseconds, archiveLoaded, closing);
            if (!closing) UpdateState();
        }
    }
}

