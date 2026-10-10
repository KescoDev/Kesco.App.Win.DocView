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
    private Func<bool,Task<bool>>? consoleSwitch;
    private OwnedTrayIcon? trayIcon;
    internal void ConfigureConsoleLaunch(Func<bool,Task<bool>> change) => consoleSwitch=change;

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
            initialTray = false; ShowStartupNews();
            return ActivateLaunchWindow()
                ? Result(LegacyLaunchOutcome.Completed, "LaunchActivated")
                : Result(LegacyLaunchOutcome.Refused, "LaunchForegroundUnavailable");
        }
        if (command is ExitLaunch)
        {
            // Original OnClosing still owns the Save/Discard/Cancel decision; this does not claim physical exit.
            Close(); return Result(LegacyLaunchOutcome.Queued, "LaunchCloseRequested");
        }
        if (initializingWorkspace || !archiveLoaded) return Result(LegacyLaunchOutcome.Refused, "LaunchWorkspaceNotReady");
        if (command is not TrayLaunch && !ActivateLaunchWindow())
            logger.LogWarning(new EventId(1065, "LaunchForegroundUnavailable"), "Launch foreground unavailable; captured business command retains its original dispatch");
        switch (command)
        {
            case OpenDocumentLaunch request:
                if (launchTargets is null) return Result(LegacyLaunchOutcome.Refused, "LaunchNativeTargetAdapterUnavailable");
                // Source HideForm.OpenDocWithCheckedIdAndImageId parses force and assigns
                // returnForce for main navigation, but the active legacy tree never reads it.
                // Do not invent a replication write/request for this historical no-op flag.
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
            case SearchLaunch request: return await ExecuteSearchCallbackAsync(request,token);
            case CheckSimilarLaunch request: return await ExecuteSimilarCallbackAsync(request,token);
            case ComposeMessageLaunch request:
                if (workWindow is not null || messageSelectionPreparing) return Result(LegacyLaunchOutcome.Busy, "LaunchMessageBusy");
                if (request.OpenDocument)
                {
                    if (launchTargets is null) return Result(LegacyLaunchOutcome.Refused, "LaunchNativeTargetAdapterUnavailable");
                    var document = await launchTargets.ResolveAsync(new(request.DocumentId, null), token);
                    await OpenDocumentAsync(document.Context, document.DocumentId, token);
                }
                var composer = await CreateCapturedComposerAsync(new DocumentNodeContext(request.DocumentId), [request.DocumentId], this, token, request);
                var composerClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                workWindow = composer;
                composer.Closed += (_, _) => { if (ReferenceEquals(workWindow, composer)) workWindow = null; composerClosed.TrySetResult(); UpdateState(); };
                try { composer.Show(); UpdateState(); await OwnedWindowRequest.ObserveAsync(composer, composerClosed.Task, token); }
                finally { await composer.CloseOwnedAsync(); }
                return Result(LegacyLaunchOutcome.Completed, "LaunchMessageComposerClosed");
            case PrintDocumentsLaunch: return Result(LegacyLaunchOutcome.NoAction, "LaunchOriginalPrintDocsNoOp");
            case OpenFileLaunch request:
                string fileKey = "IncomingFile:" + request.Path;
                if (!featureWindows.ContainsKey(fileKey) && featureWindows.Count + featureConstructions.Count(entry => !entry.Value.IsCompleted) >= 6)
                    return Result(LegacyLaunchOutcome.Busy, "LaunchFileWindowCapacity");
                await OpenIncomingFileAsync(request.Path);
                if (!featureWindows.ContainsKey(fileKey)) return Result(LegacyLaunchOutcome.Refused, "LaunchFileViewUnavailable");
                return Result(LegacyLaunchOutcome.Completed, "LaunchFileViewOpened");
            case ConsoleLaunch request:
                return Result(consoleSwitch is not null && await consoleSwitch(request.Enabled) ? LegacyLaunchOutcome.Completed : LegacyLaunchOutcome.Refused,"LaunchConsoleSwitch");
            case TrayLaunch:
                trayIcon ??= new(this);trayIcon.Hide();return Result(LegacyLaunchOutcome.Completed,"LaunchTrayHidden");
            case LegacySendDocsLaunch: return Result(LegacyLaunchOutcome.NoAction, "LaunchOriginalSendDocsNoOp");
            default: return Result(LegacyLaunchOutcome.Refused, "LaunchConsumerUnavailable");
        }
    }
    private static LegacyLaunchReceipt Result(LegacyLaunchOutcome outcome, string code) => new(Guid.Empty, outcome, code);
}
