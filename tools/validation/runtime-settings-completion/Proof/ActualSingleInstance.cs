using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Program
{
    private static async Task<int> ActualSingleInstanceAsync(string[] args)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(75));
        var token = deadline.Token;
        while (!File.Exists(args[0])) await Task.Delay(20, token);
        Process? main = null, secondary = null;
        string invocation = Guid.NewGuid().ToString("N");
        var checks = new List<string>(); string? failure = null;
        try
        {
            PinEntry(args);
            main = Start();
            var root = await WaitWindow(main, "DocView.MainWindow", token);
            await Wait(() => Find(root, "Archive.Refresh")?.Current.IsEnabled == true, token);
            root.SetFocus();
            await Wait(() => GetForegroundWindow() == (nint)root.Current.NativeWindowHandle, token);
            checks.Add("OwnedPrimaryReadyAndForeground");
            await Repeat("VisibleSecondaryForwardsWithoutAnotherMain");
            var state = (WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern);
            state.SetWindowVisualState(WindowVisualState.Minimized);
            await Wait(() => state.Current.WindowVisualState == WindowVisualState.Minimized, token);
            await Repeat("MinimizedPrimaryRestoredAndActuallyForeground");
            if (state.Current.WindowVisualState == WindowVisualState.Minimized)
                throw new InvalidOperationException("PrimaryNotRestored");
            await CloseOwnedAppAsync(main, token);
            if (main.ExitCode != 0) throw new InvalidOperationException("PrimaryNormalExitFailed");
            checks.Add("PrimaryListenerAndQueueNormalDrain");
            main.Dispose(); main = Start();
            root = await WaitWindow(main, "DocView.MainWindow", token);
            await Wait(() => Find(root, "Archive.Refresh")?.Current.IsEnabled == true, token);
            checks.Add("ReleasedRouteCanRestartWithSameIdentity");
            await CloseOwnedAppAsync(main, token);
            if (main.ExitCode != 0) throw new InvalidOperationException("RestartNormalExitFailed");
            main.Dispose(); main = Start(); secondary = Start();
            await Wait(() => main.HasExited || secondary.HasExited, token);
            if (main.HasExited)
            {
                if (main.ExitCode != 0) throw new InvalidOperationException("SimultaneousSecondaryFailed");
                main.Dispose(); main = secondary; secondary = null;
            }
            else
            {
                if (secondary.ExitCode != 0) throw new InvalidOperationException("SimultaneousSecondaryFailed");
                secondary.Dispose(); secondary = null;
            }
            root = await WaitWindow(main, "DocView.MainWindow", token);
            await Wait(() => Find(root, "Archive.Refresh")?.Current.IsEnabled == true, token);
            if (OwnWindows(main.Id).Count(window => Id(window) == "DocView.MainWindow") != 1)
                throw new InvalidOperationException("SimultaneousMainCountChanged");
            checks.Add("SimultaneousActualStartsElectOnePrimaryAndQueueBeforeReadiness");
            // Deliberate crash of this retained own test Process only; no process-name lookup.
            main.Kill(); await main.WaitForExitAsync(token); main.Dispose(); main = Start();
            root = await WaitWindow(main, "DocView.MainWindow", token);
            await Wait(() => Find(root, "Archive.Refresh")?.Current.IsEnabled == true, token);
            checks.Add("OwnPrimaryCrashReleasesKernelRouteAndAllowsRestart");
            await CloseOwnedAppAsync(main, token);
            if (main.ExitCode != 0) throw new InvalidOperationException("CrashRestartNormalExitFailed");

            Process Start()
            {
                var start = new ProcessStartInfo(args[2]) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = args[1] };
                foreach (string value in new[] { "--demo", "--synthetic-invocation", invocation, "--full-page-cache", "false",
                    "--demo-display-profile", Path.Combine(args[1], "profile.json"), "--log-directory", Path.Combine(args[1], "Logs") })
                    start.ArgumentList.Add(value);
                return Process.Start(start)!;
            }
            async Task Repeat(string check)
            {
                secondary = Start(); bool secondWindow = false;
                while (!secondary.HasExited)
                {
                    secondWindow |= OwnWindows(secondary.Id).Count != 0;
                    await Task.Delay(5, token);
                }
                if (secondary.ExitCode != 0 || secondWindow) throw new InvalidOperationException("SecondaryStartedUiOrFailedForward");
                await Wait(() => GetForegroundWindow() == (nint)root.Current.NativeWindowHandle, token);
                if (OwnWindows(main!.Id).Count(window => Id(window) == "DocView.MainWindow") != 1)
                    throw new InvalidOperationException("PrimaryMainWindowCountChanged");
                checks.Add(check); secondary.Dispose(); secondary = null;
            }
        }
        catch (Exception error) { failure = error is InvalidOperationException ? error.Message : error.GetType().Name; }
        finally { await DrainActual(secondary); await DrainActual(main); }
        File.WriteAllText(Path.Combine(args[1], "actual-single-instance.json"), JsonSerializer.Serialize(new
        {
            Success = failure is null, Failure = failure, Checks = checks, ActualDocViewEntry = true,
            ExplicitSyntheticInvocation = invocation, LiveDatabaseWrites = false,
            NotRun = new[] { "Modal", "Tray", "UnresponsivePrimary", "DifferentExePaths", "OtherSidSession", "Console" }
        }));
        return failure is null ? 0 : 1;
    }
}
