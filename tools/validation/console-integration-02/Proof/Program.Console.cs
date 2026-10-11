using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using DocView.Infrastructure;

internal static partial class Program
{
    private static async Task<int> ConsoleAsync(string[] args)
    {
        string root = args[1], mainPath = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(args[2]))!, "DocView.exe");
        string identity = Guid.NewGuid().ToString("N"); var checks = new List<string>(); string? failure = null;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(85)); var token = deadline.Token;
        Process? main = null, observer = null, second = null;
        try
        {
            main = Start(true);
            AutomationElement? window = null;
            await Wait(async () => { window = AutomationElement.RootElement.FindFirst(TreeScope.Children,
                new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, main.Id), new PropertyCondition(AutomationElement.AutomationIdProperty, "DocView.MainWindow"))); await Task.CompletedTask; return window is not null; });
            var client = new ManagementDiagnosticClient(identity); long sequence = 0;
            await Wait(async () =>
            {
                var response = await client.ReadAsync(sequence, token);
                foreach (var item in response.Events)
                {
                    sequence = item.Sequence;
                    if (item.EventId == 3110 && item.Properties.TryGetValue("ObserverPid", out string? value) && int.TryParse(value, out int pid)) observer = Process.GetProcessById(pid);
                }
                return observer is not null;
            });
            if (observer!.SessionId != main.SessionId || observer.Id == main.Id || observer.HasExited) throw new InvalidOperationException("SeparateObserverNotAlive");
            Mark("ActualPublicConsoleOneGuiSeparateLiveObserver");
            second = Start(false); await second.WaitForExitAsync(token); if (second.ExitCode != 0) throw new InvalidOperationException("RepeatedPlainFailed"); second.Dispose(); second = null;
            Mark("RepeatedPlainForwardNoSecondGui");
            await Task.Delay(1000, token);
            FreeConsole(); if (!AttachOwnedObserverConsole((uint)observer.Id)) throw new InvalidOperationException("OwnedObserverConsoleAttachFailed");
            try
            {
                Key(0x1B, '\u001b'); await Task.Delay(200, token); Key(0x59, 'y');
            }
            finally { FreeConsole(); }
            await observer.WaitForExitAsync(token); if (observer.ExitCode != 0 || main.HasExited) throw new InvalidOperationException("ObserverEscapeKilledGui");
            Mark("ActualObserverEscConfirmedExitGuiSurvives");
            observer.Dispose(); observer = null;
            foreach (string route in new[] { "CtrlC", "WindowClose" })
            {
                second = Start(true); int parent = second.Id; DateTime started = second.StartTime.ToUniversalTime();
                await second.WaitForExitAsync(token); if (second.ExitCode != 0) throw new InvalidOperationException("ExitRouteForwardFailed");
                second.Dispose(); second = null;
                await Wait(async () => { await Task.CompletedTask; observer = OwnedChild(parent, started, main.SessionId, mainPath); return observer is not null; });
                FreeConsole(); await Wait(async () => { await Task.CompletedTask; return !observer!.HasExited && AttachOwnedObserverConsole((uint)observer.Id); });
                if (route == "CtrlC")
                {
                    SetConsoleCtrlHandler(IntPtr.Zero, true);
                    try
                    {
                        if (!GenerateConsoleCtrlEvent(0, 0)) throw new InvalidOperationException("OwnCtrlCFailed");
                        // Delivery is asynchronous: keep the test process protected and attached until handled.
                        await observer!.WaitForExitAsync(token);
                    }
                    finally { FreeConsole(); SetConsoleCtrlHandler(IntPtr.Zero, false); }
                }
                else
                {
                    IntPtr console = GetConsoleWindow(); FreeConsole();
                    if (console == IntPtr.Zero || !PostMessage(console, 0x0010, IntPtr.Zero, IntPtr.Zero)) throw new InvalidOperationException("OwnConsoleCloseFailed");
                }
                await observer!.WaitForExitAsync(token);
                if (main.HasExited || (route == "CtrlC" && observer.ExitCode != 0)) throw new InvalidOperationException("ObserverExitRouteAffectedGui");
                Mark("ActualObserver" + route + "ExitGuiSurvives"); observer.Dispose(); observer = null;
            }
            second = Start(true); int secondPid = second.Id; DateTime secondStarted = second.StartTime.ToUniversalTime();
            await second.WaitForExitAsync(token);
            if (second.ExitCode != 0) throw new InvalidOperationException("RepeatedConsoleFailed");
            second.Dispose(); second = null;
            await Wait(async () => { await Task.CompletedTask; observer = OwnedChild(secondPid, secondStarted, main.SessionId, mainPath); return observer is not null; });
            if (main.HasExited || observer!.HasExited) throw new InvalidOperationException("RepeatedConsoleDidNotBorrowResident");
            Mark("RepeatedConsoleOneResidentNewObserver");
            FreeConsole(); await Wait(async () => { await Task.CompletedTask; return !observer.HasExited && AttachOwnedObserverConsole((uint)observer.Id); });
            try
            {
                Key(0x32, '2'); await Task.Delay(200, token);
                foreach (ushort key in new ushort[] { 0x70, 0x71, 0x72, 0x73, 0x74 }) { Key(key, '\0'); await Task.Delay(100, token); }
                Key(0x50, 'p'); Key(0x50, 'p'); Key(0x1B, '\u001b');
            }
            finally { FreeConsole(); }
            Mark("ActualObserverFivePresetKeysAndPauseResume");
            var refresh = window!.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "Archive.Refresh"));
            await Wait(async () => { await Task.CompletedTask; return refresh is not null && refresh.Current.IsEnabled; });
            ((InvokePattern)refresh!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            bool measured = false;
            await Wait(async () =>
            {
                var response = await client.ReadAsync(sequence, token);
                foreach (var item in response.Events) { sequence = item.Sequence; if (item.EventId == 3100) measured = true; }
                return measured;
            });
            Mark("RealGuiRefreshProducesTypedOperationAfterObserverExit");
            ((WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern)).Close(); await main.WaitForExitAsync(token);
            if (main.ExitCode != 0) throw new InvalidOperationException("GuiNormalDrainFailed"); Mark("ActualGuiHostNormalDrain");
            await Task.Delay(1200, token);
            if (observer.HasExited) throw new InvalidOperationException("ObserverUnexpectedExitOnResidentDisconnect");
            FreeConsole(); if (!AttachOwnedObserverConsole((uint)observer.Id)) throw new InvalidOperationException("OfflineOwnConsoleAttachFailed");
            try { Key(0x1B, '\u001b'); await Task.Delay(100, token); Key(0x59, 'y'); } finally { FreeConsole(); }
            await observer.WaitForExitAsync(token); if (observer.ExitCode != 0) throw new InvalidOperationException("OfflineObserverNormalExitFailed");
            Mark("ResidentDisconnectObserverIndependentFiniteExit");
            observer.Dispose(); observer = null; main.Dispose(); main = Start(true, fatal: true);
            int fatalParent = main.Id; DateTime fatalStarted = main.StartTime.ToUniversalTime();
            AutomationElement? errorWindow = null;
            await Wait(async () => { await Task.CompletedTask; errorWindow = AutomationElement.RootElement.FindFirst(TreeScope.Children,
                new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, fatalParent), new PropertyCondition(AutomationElement.AutomationIdProperty, "Startup.Error.Window"))); return errorWindow is not null; });
            await Wait(async () => { await Task.CompletedTask; observer = OwnedChild(fatalParent, fatalStarted, main.SessionId, mainPath); return observer is not null; });
            var closeError = errorWindow!.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "Startup.Error.Close"));
            ((InvokePattern)closeError.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); await main.WaitForExitAsync(token);
            if (main.ExitCode != 1) throw new InvalidOperationException("FatalStartupExitNotOne");
            FreeConsole(); await Wait(async () => { await Task.CompletedTask; return !observer!.HasExited && AttachOwnedObserverConsole((uint)observer.Id); });
            try { Key(0x1B, '\u001b'); await Task.Delay(100, token); Key(0x59, 'y'); } finally { FreeConsole(); }
            await observer!.WaitForExitAsync(token); if (observer.ExitCode != 0) throw new InvalidOperationException("FatalObserverDrainFailed");
            Mark("ActualPublicConsoleStartupFailureGuiAndObserverFiniteIndependentDrain");
        }
        catch (Exception error) { failure = error.GetType().Name + ": " + error.Message; }
        finally
        {
            // Failures are retained for the outer finite owned-process supervisor; no foreign cleanup.
            main?.Dispose(); observer?.Dispose(); second?.Dispose();
        }
        File.WriteAllText(Path.Combine(root, "actual-console.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure, Checks = checks,
            ActualExeSha256 = Hash(mainPath), InfrastructureSha256 = Hash(typeof(ManagementDiagnosticClient).Assembly.Location), RealSql = false, RegistryWrites = false }));
        return failure is null ? 0 : 1;
        void Mark(string name) { checks.Add(name); File.WriteAllText(Path.Combine(root, "console-progress.json"), JsonSerializer.Serialize(checks)); }
        Process Start(bool console, bool fatal = false)
        {
            var start = new ProcessStartInfo(mainPath) { UseShellExecute = false };
            if (console) start.ArgumentList.Add("--console");
            foreach (string value in new[] { "--demo", "--synthetic-invocation", identity, "--log-directory", Path.Combine(root, "logs"), "--full-page-cache", "false", "--demo-display-profile", Path.Combine(root, "display.json") }) start.ArgumentList.Add(value);
            if (fatal) start.ArgumentList.Add("--sql-notifications");
            return Process.Start(start) ?? throw new InvalidOperationException("OwnEntryStartFailed");
        }
        async Task Wait(Func<Task<bool>> condition)
        { while (!await condition()) { token.ThrowIfCancellationRequested(); await Task.Delay(100, token); } }
    }
    private static void Key(ushort code, char character)
    {
        var input = new[] { new ConsoleInput { EventType = 1, Down = 1, Repeat = 1, Code = code, Character = character }, new ConsoleInput { EventType = 1, Repeat = 1, Code = code, Character = character } };
        // The proof is launched with redirected standard handles. AttachConsole does not
        // guarantee replacing those inherited handles; open the attached console explicitly.
        using var attachedInput = CreateFile("CONIN$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (attachedInput.IsInvalid || !WriteConsoleInput(attachedInput.DangerousGetHandle(), input, (uint)input.Length, out _))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "OwnConsoleInputFailed");
    }
    private static Process? OwnedChild(int parent, DateTime started, int session, string executable)
    {
        IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) throw new InvalidOperationException("OwnChildSnapshotFailed");
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>(), Exe = "" };
            if (!Process32First(snapshot, ref entry)) return null;
            do
            {
                if (entry.Parent != (uint)parent) continue;
                Process? candidate = null;
                try
                {
                    candidate = Process.GetProcessById((int)entry.Id);
                    if (!candidate.HasExited && candidate.SessionId == session && candidate.StartTime.ToUniversalTime() >= started &&
                        string.Equals(candidate.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase)) return candidate;
                }
                catch (InvalidOperationException) { }
                candidate?.Dispose();
            } while (Process32Next(snapshot, ref entry));
            return null;
        }
        finally { CloseHandle(snapshot); }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Id; public UIntPtr Heap; public uint Module, Threads, Parent;
        public int Priority; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [StructLayout(LayoutKind.Explicit, Size = 20)]
    private struct ConsoleInput
    {
        [FieldOffset(0)] public ushort EventType;
        [FieldOffset(4)] public int Down;
        [FieldOffset(8)] public ushort Repeat;
        [FieldOffset(10)] public ushort Code;
        [FieldOffset(12)] public ushort Scan;
        [FieldOffset(14)] public char Character;
        [FieldOffset(16)] public uint Control;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint GetConsoleProcessList(uint[] processes, uint count);
    private static bool AttachOwnedObserverConsole(uint pid)
    {
        if (!AttachConsole(pid)) return false;
        var processes = new uint[16];
        uint count = GetConsoleProcessList(processes, (uint)processes.Length);
        // A just-started GUI child can still inherit the launcher's console before AllocConsole.
        // Never inject a control event into that transient console.
        if (count == 2 && processes.Take((int)count).Contains(pid) &&
            processes.Take((int)count).All(id => id == pid || id == (uint)Environment.ProcessId)) return true;
        FreeConsole(); return false;
    }
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();
    [DllImport("kernel32.dll")] private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);
    [DllImport("kernel32.dll")] private static extern bool GenerateConsoleCtrlEvent(uint control, uint group);
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int type);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool WriteConsoleInput(IntPtr handle, ConsoleInput[] input, uint length, out uint written);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
}
