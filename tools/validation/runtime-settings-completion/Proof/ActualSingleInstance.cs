using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static partial class Program
{
    private static async Task<int> ActualSingleInstanceAsync(string[] args)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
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
            nint mainHandle = (nint)root.Current.NativeWindowHandle;
            secondary = Start(command: "/tray"); await secondary.WaitForExitAsync(token);
            if (secondary.ExitCode != 0) throw new InvalidOperationException("TrayForwardFailed");
            secondary.Dispose(); secondary = null;
            await Wait(() => !RouteWindowVisible(mainHandle), token);
            await Repeat("TrayPrimaryRestoredThroughAuthenticatedSecondary");

            string copied = Path.GetFullPath(Path.Combine(args[1], "OwnCopiedEntry"));
            if (!copied.StartsWith(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("CopiedEntryOutsidePrivateTemp");
            Directory.CreateDirectory(copied);
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(args[2])!, "*", SearchOption.TopDirectoryOnly))
                File.Copy(file, Path.Combine(copied, Path.GetFileName(file)), overwrite: false);
            await Repeat("DifferentCopiedExeRootForwardsToStableSidSessionProductOwner", Path.Combine(copied, Path.GetFileName(args[2])));

            // Suspend only the retained own primary, never enumerate or stop a foreign process.
            if (RouteSuspend(main.SafeHandle) != 0) throw new InvalidOperationException("OwnedPrimarySuspendRefused");
            try
            {
                secondary = Start(); await secondary.WaitForExitAsync(token);
                if (secondary.ExitCode != 3 || OwnWindows(secondary.Id).Count != 0)
                    throw new InvalidOperationException("UnresponsivePrimaryCausedDuplicateUiOrUnconfirmedSuccess");
                checks.Add("UnresponsiveOwnedPrimaryRefusesSecondaryWithoutDuplicateUiOrRetry");
                secondary.Dispose(); secondary = null;
            }
            finally { if (RouteResume(main.SafeHandle) != 0) throw new InvalidOperationException("OwnedPrimaryResumeFailed"); }
            await Repeat("ResumedOwnedPrimaryRetainsOneUsableRoute");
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

            Process Start(string? executable = null, string? command = null)
            {
                var start = new ProcessStartInfo(executable ?? args[2]) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = args[1] };
                foreach (string value in new[] { "--demo", "--synthetic-invocation", invocation, "--full-page-cache", "false",
                    "--demo-display-profile", Path.Combine(args[1], "profile.json"), "--log-directory", Path.Combine(args[1], "Logs") })
                    start.ArgumentList.Add(value);
                if (command is not null) start.ArgumentList.Add(command);
                return Process.Start(start)!;
            }
            async Task Repeat(string check, string? executable = null)
            {
                secondary = Start(executable); bool secondWindow = false;
                while (!secondary.HasExited)
                {
                    secondWindow |= OwnWindows(secondary.Id).Count != 0;
                    await Task.Delay(5, token);
                }
                if (secondary.ExitCode != 0 || secondWindow) throw new InvalidOperationException("SecondaryStartedUiOrFailedForward");
                root = await WaitWindow(main!, "DocView.MainWindow", token);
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
            NotRun = new[] { "Modal", "ActualOtherSidSessionRequiresSeparateIdentitySession", "ConsoleRequiresPinnedBContract" }
        }));
        return failure is null ? 0 : 1;
    }
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RouteWindowVisible(nint window);
    [DllImport("ntdll.dll", EntryPoint = "NtSuspendProcess")] private static extern int RouteSuspend(SafeProcessHandle process);
    [DllImport("ntdll.dll", EntryPoint = "NtResumeProcess")] private static extern int RouteResume(SafeProcessHandle process);
}
