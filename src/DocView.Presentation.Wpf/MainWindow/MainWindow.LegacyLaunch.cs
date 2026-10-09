using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private LegacyLaunchDispatcher? launches;
    private LegacyLaunchTargetService? launchTargets;

    /// <summary>Composition installs one owned queue; commands execute only after actual workspace initialization.</summary>
    internal void ConfigureLegacyLaunch(LegacyLaunchDispatcher dispatcher, LegacyLaunchTargetService? targets)
    {
        Dispatcher.VerifyAccess(); if (launches is not null) throw new InvalidOperationException("Launch owner already installed.");
        launches = dispatcher; launchTargets = targets;
    }

    /// <summary>Existing UI/application workflows own rights, windows, effects and dirty transitions; the parser owns none.</summary>
    internal async Task<LegacyLaunchReceipt> ExecuteLegacyLaunchAsync(LegacyLaunchCommand command, CancellationToken token)
    {
        Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (closing) return Result(LegacyLaunchOutcome.ShuttingDown, "LaunchWindowClosing");
        if (command is ActivateLaunch)
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show(); Activate(); return Result(LegacyLaunchOutcome.Completed, "LaunchActivated");
        }
        if (command is ExitLaunch)
        {
            // Original OnClosing still owns the Save/Discard/Cancel decision; this does not claim physical exit.
            Close(); return Result(LegacyLaunchOutcome.Queued, "LaunchCloseRequested");
        }
        if (initializingWorkspace || !archiveLoaded) return Result(LegacyLaunchOutcome.Refused, "LaunchWorkspaceNotReady");
        switch (command)
        {
            case OpenDocumentLaunch request:
                if (launchTargets is null) return Result(LegacyLaunchOutcome.Refused, "LaunchNativeTargetAdapterUnavailable");
                if (request.Replicate) return Result(LegacyLaunchOutcome.Refused, "LaunchReplicationContractUnavailable");
                var target = await launchTargets.ResolveAsync(request, token);
                token.ThrowIfCancellationRequested(); if (closing) return Result(LegacyLaunchOutcome.ShuttingDown, "LaunchWindowClosing");
                if (request.NewWindow)
                {
                    await OpenDocumentAsync(target.Context, target.DocumentId, token);
                    if (!documentWindows.TryGetValue(new(target.Context, target.DocumentId), out var child)) throw new LegacyLaunchException("LaunchChildUnavailable");
                    await child.ApplyLaunchSelectionAsync(request, token);
                }
                else
                {
                    await workspace.GoToCatalogAsync(target.DocumentId);
                    token.ThrowIfCancellationRequested();
                    if (workspace.Details?.DocumentId != target.DocumentId || model.Preview is null) throw new LegacyLaunchException("LaunchMainNavigationRefused");
                    await LegacyPreviewLaunchSelection.ApplyAsync(model.Preview, request.ImageId, request.Page, token);
                }
                return Result(LegacyLaunchOutcome.Completed, "LaunchDocumentDisplayed");
            case OpenCatalogLaunch request:
                return Result(await workspace.GoToCatalogPathAsync(CatalogPath.Parse(request.Path), token) ? LegacyLaunchOutcome.Completed : LegacyLaunchOutcome.Refused, "LaunchCatalogNavigation");
            case SearchLaunch request when request.Callback is null:
                if (!CanOpenSearch) return Result(LegacyLaunchOutcome.Busy, "LaunchSearchBusy");
                await OpenSourceSearchAsync(request.CriteriaXml, remember: true); return Result(LegacyLaunchOutcome.Completed, "LaunchSearchClosed");
            case SearchLaunch: return Result(LegacyLaunchOutcome.Refused, "LaunchSearchCallbackContractUnavailable");
            case CheckSimilarLaunch: return Result(LegacyLaunchOutcome.Refused, "LaunchSimilarCallbackContractUnavailable");
            case ComposeMessageLaunch: return Result(LegacyLaunchOutcome.Refused, "LaunchMessageConsumerPendingR02");
            case PrintDocumentsLaunch: return Result(LegacyLaunchOutcome.Refused, "LaunchPrintConsumerPendingR08");
            case OpenFileLaunch: return Result(LegacyLaunchOutcome.Refused, "LaunchFileConsumerPendingR07");
            case ConsoleLaunch: return Result(LegacyLaunchOutcome.Refused, "LaunchConsoleRequiresStartupConfiguration");
            case TrayLaunch: return Result(LegacyLaunchOutcome.Refused, "LaunchTrayConsumerUnavailable");
            case LegacySendDocsLaunch: return Result(LegacyLaunchOutcome.NoAction, "LaunchOriginalSendDocsNoOp");
            default: return Result(LegacyLaunchOutcome.Refused, "LaunchConsumerUnavailable");
        }
    }
    private static LegacyLaunchReceipt Result(LegacyLaunchOutcome outcome, string code) => new(Guid.Empty, outcome, code);
}
