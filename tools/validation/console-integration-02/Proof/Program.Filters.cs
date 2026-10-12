using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging;

internal static partial class Program
{
    private static async Task<int> FilterObserverAsync(string[] args)
    {
        try { return await new ManagementConsoleEntryPoint(Path.Combine(args[2], "logs"), new NoConnectionEditing(), args[1],
            navigation => File.AppendAllText(Path.Combine(args[2], "filter-navigation.txt"), navigation + "\n")).RunAsync(); }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(args[2], "filter-observer-failure.json"), JsonSerializer.Serialize(new { Type = error.GetType().FullName,
                error.HResult, Message = DiagnosticText.Protect(error.Message), Frames = new StackTrace(error, false).GetFrames().Take(12)
                    .Select(frame => frame.GetMethod()).Select(method => method?.DeclaringType?.FullName + "." + method?.Name) }));
            return 1;
        }
    }
    private sealed class NoConnectionEditing : IManagementConnectionEditor
    { public IConnectionDraft Open(string key) => throw new InvalidOperationException("No registry or SQL edits in owned filter proof."); }
    private static async Task<int> FiltersAsync(string[] args)
    {
        string root = Path.GetFullPath(args[1]); if (!root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return 2;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(110)); var token = deadline.Token;
        string identity = Guid.NewGuid().ToString("N"), rawConnection = "fixture-connection-" + Guid.NewGuid().ToString("N"), rawSql = "fixture-sql-" + Guid.NewGuid().ToString("N");
        string rawParameter = "fixture-parameter-" + Guid.NewGuid().ToString("N"), rawException = "fixture-error-" + Guid.NewGuid().ToString("N");
        var checks = new List<string>(); string? failure = null; Process? child = null;
        await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs"), QueueCapacity = 4096, DisableAnonymization = false });
        using var factory = DocViewLoggingComposition.CreateFactory(provider); var log = factory.CreateLogger("SyntheticConsoleFilters");
        await using var host = new ManagementDiagnosticHost(provider, log, identity); await host.StartAsync(token);
        var alpha = SqlConnectionIdentity.Capture("DS_doc", "Server=Alpha;Database=Fixture;User ID=U;Password=" + rawConnection);
        var beta = SqlConnectionIdentity.Capture("DS_doc", "Server=Beta;Database=Fixture;User ID=U;Password=" + rawConnection);
        var person = SqlConnectionIdentity.Capture("DS_person", alpha.Raw);
        long stamp = Stopwatch.GetTimestamp() - Stopwatch.Frequency;
        void Sql(SqlConnectionObservation connection, string ds, OperationOutcome outcome, double? duration, bool matching = true)
            => host.PublishSql(new(Guid.NewGuid(), null, ds, "Fixture.Read", "Text", null, false, new Dictionary<string, string>(), outcome,
                ClientDuration: duration is { } ms ? TimeSpan.FromMilliseconds(ms) : null,
                RawCommandText: (matching ? "exec [dbo].[sp_FilterFixture] " : "SELECT 2 ") + "-- " + rawSql,
                ParameterValues: new Dictionary<string, string> { ["@fixture"] = rawParameter }, RawError: rawException,
                Connection: connection, StartTick: stamp, Frequency: Stopwatch.Frequency));
        Sql(alpha, "DS_doc", OperationOutcome.Error, 500.1); Sql(alpha, "DS_doc", OperationOutcome.Error, 500);
        Sql(beta, "DS_doc", OperationOutcome.Timeout, 1500); Sql(alpha, "DS_doc", OperationOutcome.Success, 1500);
        Sql(alpha, "DS_doc", OperationOutcome.Cancelled, 1500); Sql(alpha, "DS_doc", OperationOutcome.Error, null);
        Sql(alpha, "DS_doc", OperationOutcome.Error, 600, matching: false); Sql(person, "DS_person", OperationOutcome.Error, 900);
        Sql(alpha, "DS_doc", OperationOutcome.Active, null);
        foreach (var level in Enum.GetValues<LogLevel>().Where(x => x != LogLevel.None)) log.Log(level, new EventId(3301), "Synthetic level {Level}; {Password}", level, rawException);
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string value in new[] { "FilterObserver", identity, root }) start.ArgumentList.Add(value);
            child = Process.Start(start) ?? throw new InvalidOperationException("OwnedFilterObserverStartFailed");
            long childStart = child.StartTime.ToUniversalTime().Ticks;
            if (child.SessionId != Process.GetCurrentProcess().SessionId) throw new InvalidOperationException("OwnedFilterObserverSessionMismatch");
            await Wait(() => Task.FromResult(File.Exists(Path.Combine(root, "filter-navigation.txt"))));
            FreeConsole(); await Wait(() => Task.FromResult(!child.HasExited && AttachOwnedObserverConsole((uint)child.Id)));
            await Task.Delay(250, token); Key(0x32, '2'); await Probe("Screen=2", "Visible=13");
            Key(0x46, 'f'); Key(0x32, '2'); await Probe("Screen=8", "Importance=Errors", "Visible=8");
            Key(0x45, 'e'); Key(0x1B, '\u001b'); await Probe("Screen=2", "Importance=Errors", "Quick=AllErrors", "Visible=8"); Mark("ActualQuickAllErrorsAndEscapeDiscardDraft");
            Key(0x46, 'f'); Key(0x35, '5'); Key(0x54, 't'); Text("500"); Key(0x0D, '\r');
            Key(0x51, 'q'); Text("sp_FilterFixture"); Key(0x0D, '\r');
            Key(0x4B, 'k'); await Task.Delay(200, token); Key(0x20, ' '); Key(0x0D, '\r');
            Key(0x0D, '\r'); await Probe("Screen=2", "Source=Sql", "Importance=Errors", "Visible=1"); Mark("ActualSqlErrorConnectionStrictDurationAndTextIntersection");
            Key(0x0D, '\r'); await Task.Delay(200, token); string detail = ReadOwnedConsoleText();
            if (!detail.Contains(rawConnection, StringComparison.Ordinal) || !detail.Contains(rawSql, StringComparison.Ordinal) || !detail.Contains(rawParameter, StringComparison.Ordinal))
                throw new InvalidOperationException("ActualRawDetailMissing"); Key(0x0D, '\r'); Mark("OrdinaryConsoleRawConnectionSqlAndParametersVisible");
            Key(0x46, 'f'); Key(0x4E, 'n'); Text("Fixture named"); Key(0x0D, '\r'); await Task.Delay(150, token); Key(0x0D, '\r');
            await Probe("Screen=2", "Visible=1"); Mark("ActualNamedSafeFilterSave");
            Key(0x1B, '\u001b'); Key(0x36, '6');
            string export = Path.Combine(root, "filtered-export.json"); await AcceptFilterExport(child.Id, export, token);
            await Wait(() => Task.FromResult(File.Exists(export)));
            string exported = File.ReadAllText(export); using (var json = JsonDocument.Parse(exported))
                if (json.RootElement.GetProperty("Events").GetArrayLength() != 1) throw new InvalidOperationException("ActualFilteredExportCount");
            foreach (string marker in new[] { rawConnection, rawSql, rawParameter, rawException }) if (exported.Contains(marker, StringComparison.Ordinal)) throw new InvalidOperationException("ExportRawLeak");
            Mark("ActualConsoleNativeSaveDialogAcceptedAndFilteredProtectedExport");
            Key(0x32, '2'); Key(0x46, 'f'); Key(0x52, 'r'); Key(0x1B, '\u001b'); await Probe("Screen=2", "Source=Sql", "Visible=1"); Mark("ActualResetDraftEscapePreservesAppliedIntersection");
            Key(0x46, 'f'); Key(0x51, 'q'); Text("discarded input"); Key(0x1B, '\u001b'); Key(0x1B, '\u001b'); await Probe("Screen=2", "Visible=1"); Mark("ActualPromptEscapeAndWholeDraftEscape");
            ResizeOwnedConsole(46, 18); Key(0x46, 'f'); await Task.Delay(200, token);
            if (!ReadOwnedConsoleText().Contains("ФИЛЬТРЫ", StringComparison.Ordinal)) throw new InvalidOperationException("NarrowFilterScreenMissing");
            Key(0x28, '\0'); Key(0x28, '\0'); Key(0x1B, '\u001b'); Mark("ActualNarrowConsoleResizeAndKeyboardFieldNavigation");
            ResizeOwnedConsole(110, 30);
            for (int quick = 1; quick <= 7; quick++)
            {
                Key(0x46, 'f'); Key((ushort)('0' + quick), (char)('0' + quick)); if (quick == 7) Key(0x0D, '\r');
                string source = quick < 4 ? "All" : "Sql"; string importance = quick is 2 or 5 ? "Errors" : quick is 3 or 6 ? "WarningsAndErrors" : "All";
                await Probe("Screen=8", "Source=" + source, "Importance=" + importance); Key(0x1B, '\u001b');
            }
            Mark("ActualAllSevenImmediateQuickSets");
            Key(0x46, 'f'); Key(0x31, '1'); Key(0x1B, '\u001b'); Key(0x50, 'p'); await Probe("Screen=2", "Paused=True", "Visible=15");
            log.LogError(new EventId(3302), "New event while paused {Password}", rawException); await Task.Delay(1300, token);
            await Probe("Paused=True", "Visible=15", "Collected=16"); Key(0x46, 'f'); Key(0x32, '2'); Key(0x1B, '\u001b'); await Probe("Paused=True", "Visible=8");
            Key(0x50, 'p'); await Probe("Paused=False", "Visible=9"); Mark("ActualPauseKeepsCollectingAndFiltersFrozenSnapshot");
            string settingsPath = Path.Combine(root, "logs", "console-observer.json");
            string settings = File.ReadAllText(settingsPath);
            foreach (string marker in new[] { rawConnection, rawSql, rawParameter, rawException, "sp_FilterFixture", "discarded input" })
                if (settings.Contains(marker, StringComparison.Ordinal)) throw new InvalidOperationException("SettingsRawLeak");
            Mark("ActualVersionedSettingsExcludeSessionQueriesAndRawMarkers");
            Key(0x1B, '\u001b'); Key(0x1B, '\u001b'); Key(0x59, 'y'); await child.WaitForExitAsync(token);
            if (child.ExitCode != 0 || child.StartTime.ToUniversalTime().Ticks != childStart) throw new InvalidOperationException("OwnedObserverNormalExitFailed");
            Mark("ActualOwnedObserverFiniteNormalExitResidentStillLive");
            if ((await new ManagementDiagnosticClient(identity).ReadAsync(0, token)).Snapshot.ProcessId != Environment.ProcessId) throw new InvalidOperationException("ObserverExitAffectedResident");
            await provider.DisposeAsync();
            string[] lines = Directory.GetFiles(Path.Combine(root, "logs"), "*.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).ToArray();
            string file = string.Join("\n", lines);
            foreach (string marker in new[] { rawConnection, rawSql, rawParameter, rawException }) if (file.Contains(marker, StringComparison.Ordinal)) throw new InvalidOperationException("FileRawLeak");
            if (lines.Count(x => x.Contains("SqlCommandObservation", StringComparison.Ordinal)) != 9 || lines.Count(x => x.Contains("Synthetic level", StringComparison.Ordinal)) != 6
                || !lines.Any(x => x.Contains("New event while paused", StringComparison.Ordinal)) || provider.DroppedCount != 0) throw new InvalidOperationException("FullProtectedFileEventSetIncomplete");
            Mark("AllControlledEventsReachProtectedFullFileAcrossFiltersPauseAndExit");
        }
        catch (Exception error) { failure = error.GetType().Name + ": " + error.Message; }
        finally { FreeConsole(); child?.Dispose(); }
        File.WriteAllText(Path.Combine(root, "actual-filters.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure, Checks = checks,
            ActualWindowsTui = true, ActualNativeSaveDialog = true, SyntheticProducer = true, RealSql = false, RegistryWrites = false, RawMarkersPublished = false,
            WpfAssemblySha256 = Hash(typeof(ManagementConsoleEntryPoint).Assembly.Location), CoreSha256 = Hash(typeof(DocView.Presentation.Core.ManagementView).Assembly.Location),
            InfrastructureSha256 = Hash(typeof(ManagementDiagnosticClient).Assembly.Location) }));
        return failure is null ? 0 : 1;
        void Mark(string name) { checks.Add(name); File.WriteAllText(Path.Combine(root, "filter-progress.json"), JsonSerializer.Serialize(checks)); }
        void Text(string value) { foreach (char ch in value) Key(0, ch); }
        async Task Probe(params string[] expected)
        {
            string navigation = Path.Combine(root, "filter-navigation.txt"); int before = File.Exists(navigation) ? File.ReadAllLines(navigation).Length : 0;
            Key(0x5A, 'z'); await Wait(() =>
            {
                try { string[] records = File.Exists(navigation) ? File.ReadAllLines(navigation) : []; bool matched = records.Length > before && expected.All(value => records[^1].Contains(value + ";", StringComparison.Ordinal) || records[^1].EndsWith(value, StringComparison.Ordinal));
                    if (!matched) Key(0x5A, 'z'); return Task.FromResult(matched); }
                catch (IOException) { return Task.FromResult(false); }
            });
        }
        async Task Wait(Func<Task<bool>> condition) { while (!await condition()) { token.ThrowIfCancellationRequested(); if (child?.HasExited == true) throw new InvalidOperationException("OwnedFilterObserverExitedEarly:" + child.ExitCode); await Task.Delay(50, token); } }
    }
    private static async Task AcceptFilterExport(int pid, string path, CancellationToken token)
    {
        AutomationElement? dialog = null;
        while (dialog is null)
        {
            token.ThrowIfCancellationRequested();
            dialog = AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, pid),
                new PropertyCondition(AutomationElement.NameProperty, "Сохранить JSON отчёт")));
            if (dialog is null) await Task.Delay(50, token);
        }
        var filenameHost = dialog.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "FileNameControlHost"));
        var edit = filenameHost?.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))
            ?? dialog.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), new PropertyCondition(AutomationElement.AutomationIdProperty, "1152")))
            ?? throw new InvalidOperationException("OwnedConsoleSaveFilenameMissing");
        ((ValuePattern)edit.GetCurrentPattern(ValuePattern.Pattern)).SetValue(path);
        var accept = dialog.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.AutomationIdProperty, "1")));
        ((InvokePattern)accept.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
    private static string ReadOwnedConsoleText()
    {
        using var output = CreateFile("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (output.IsInvalid || !FilterGetBufferInfo(output.DangerousGetHandle(), out var info)) throw new InvalidOperationException("OwnedConsoleOutputUnavailable");
        int length = Math.Min(65536, info.Size.X * info.Size.Y); var text = new StringBuilder(length);
        if (!FilterReadOutput(output.DangerousGetHandle(), text, (uint)length, default, out _)) throw new InvalidOperationException("OwnedConsoleOutputReadFailed");
        return text.ToString();
    }
    private static void ResizeOwnedConsole(short width, short height)
    {
        using var output = CreateFile("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (output.IsInvalid || !FilterGetBufferInfo(output.DangerousGetHandle(), out var info)) throw new InvalidOperationException("OwnedConsoleResizeOutputUnavailable");
        if (!FilterSetBufferSize(output.DangerousGetHandle(), new() { X = Math.Max(width, info.Size.X), Y = Math.Max((short)300, info.Size.Y) })) throw new InvalidOperationException("OwnedConsoleResizeBufferFailed");
        var rectangle = new FilterRect { Right = (short)(width - 1), Bottom = (short)(height - 1) };
        if (!FilterSetWindow(output.DangerousGetHandle(), true, ref rectangle) || !FilterSetBufferSize(output.DangerousGetHandle(), new() { X = width, Y = 300 })) throw new InvalidOperationException("OwnedConsoleResizeWindowFailed");
    }
    [StructLayout(LayoutKind.Sequential)] private struct FilterCoord { public short X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct FilterRect { public short Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct FilterBufferInfo { public FilterCoord Size, Cursor; public ushort Attributes; public FilterRect Window; public FilterCoord MaximumWindowSize; }
    [DllImport("kernel32.dll", EntryPoint = "GetConsoleScreenBufferInfo", SetLastError = true)] private static extern bool FilterGetBufferInfo(IntPtr output, out FilterBufferInfo info);
    [DllImport("kernel32.dll", EntryPoint = "ReadConsoleOutputCharacterW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool FilterReadOutput(IntPtr output, StringBuilder text, uint length, FilterCoord origin, out uint read);
    [DllImport("kernel32.dll", EntryPoint = "SetConsoleScreenBufferSize", SetLastError = true)] private static extern bool FilterSetBufferSize(IntPtr output, FilterCoord size);
    [DllImport("kernel32.dll", EntryPoint = "SetConsoleWindowInfo", SetLastError = true)] private static extern bool FilterSetWindow(IntPtr output, bool absolute, ref FilterRect rectangle);
}
