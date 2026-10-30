using System.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

internal static partial class Program
{
    private static bool SearchSizingInput => request.Command is "search-size-minimum" or "search-size-wide-client";
    private sealed record SearchNativeSize(Rectangle Outer, int ClientWidth, int ClientHeight, uint Dpi, long Monitor,
        Rectangle WorkArea, int MonitorScale, string RootRuntimeId);

    private static void ValidateSearchSizingRequest()
    {
        if (!SearchSizingInput) return;
        if (owner.Scenario != "Search" || ChildMode || owner.ExpectedRootAutomationId is not ("Found.Window" or "OptionsDialog") ||
            request.AutomationId != owner.ExpectedRootAutomationId || request.Role != "search-window-sizing" || request.Key.Length != 0 ||
            owner.ParameterSubmenuWindowHandle != 0 || owner.ChoicePopupWindowHandle != 0 || owner.ToolbarOverflowWindowHandle != 0 || owner.ToolbarZoomDropdownWindowHandle != 0 ||
            owner.AllowedControls.Length != 1 || owner.AllowedControls[0].Role != request.Role || owner.AllowedControls[0].AutomationId != request.AutomationId || owner.AllowedControls[0].ControlType != "Window")
            throw new InvalidOperationException("Only the exact ready Search root and one fresh root sizing observation are admitted; no child, popup, key or arbitrary dimension.");
    }

    private static void VerifySearchSizingFixture(JsonElement ready)
    {
        bool wpf = target.ProcessName == "FixtureHost";
        if ((wpf ? "Found.Window" : "OptionsDialog") != owner.ExpectedRootAutomationId) throw new InvalidOperationException("Search root kind does not match its exact helper process.");
        string readyPath = QaPath(owner.ReadyFile);
        string casePath = wpf ? Directory.GetParent(Path.GetDirectoryName(readyPath)!)!.FullName : Path.GetDirectoryName(readyPath)!;
        string jobFile = QaPath(Path.Combine(casePath, "supervisor", "owner.json"));
        var job = Read<JsonElement>(jobFile);
        if (File.Exists(Path.Combine(Path.GetDirectoryName(jobFile)!, "result.json"))) throw new InvalidOperationException("Created job already has a terminal receipt.");
        if (job.GetProperty("Purpose").GetString() != "A66_ROOT_OWNED_FIXTURE_TREE" || !job.GetProperty("RootCreatedProcess").GetBoolean() ||
            job.GetProperty("Pid").GetInt32() != owner.Pid || job.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime() ||
            !Path.GetFullPath(job.GetProperty("Executable").GetString()!).Equals(Path.GetFullPath(owner.Executable), StringComparison.OrdinalIgnoreCase) ||
            !job.GetProperty("JobAssignedBeforeResume").GetBoolean() || !job.GetProperty("JobMembershipConfirmedBeforeResume").GetBoolean() ||
            !job.GetProperty("KillOnJobClose").GetBoolean() || job.GetProperty("BreakawayAllowed").GetBoolean())
            throw new InvalidOperationException("Exact created job/PID/start/image membership receipt required.");
        using (var runner = System.Diagnostics.Process.GetProcessById(job.GetProperty("RunnerPid").GetInt32()))
            if (runner.HasExited || runner.StartTime.ToUniversalTime() != job.GetProperty("RunnerStartedUtc").GetDateTime().ToUniversalTime())
                throw new InvalidOperationException("Exact owning runner must still be alive.");
        using (var image = File.OpenRead(owner.Executable))
            if (Convert.ToHexString(SHA256.HashData(image)) != job.GetProperty("FixtureSha256").GetString()) throw new InvalidOperationException("Created helper image no longer matches its job pin.");
        if (target.SessionId != System.Diagnostics.Process.GetCurrentProcess().SessionId) throw new InvalidOperationException("Same interactive session required.");
        if (wpf)
        {
            var fixture = ready.GetProperty("SearchFixture");
            if (ready.GetProperty("FixtureMode").GetString() != "SearchInitial" || ready.GetProperty("ProductView").GetString() != "DocView.Presentation.Wpf.SourceSearchWindow" ||
                !ready.GetProperty("ActualProductView").GetBoolean() || ready.GetProperty("ProcessRenderMode").GetString() != "Default" ||
                ready.GetProperty("DiagnosticSoftwareRenderingOverride").GetBoolean() || ready.GetProperty("ProductMinWidth").GetDouble() != 528 || ready.GetProperty("ProductMinHeight").GetDouble() != 456 ||
                fixture.GetProperty("State").GetString() is not ("Empty" or "Filled") || !fixture.GetProperty("CriteriaLoaded").GetBoolean() || fixture.GetProperty("IsBusy").GetBoolean() ||
                fixture.GetProperty("SqlCalls").GetInt32() != 0 || fixture.GetProperty("ActualWrites").GetInt32() != 0 || fixture.GetProperty("ForbiddenEffectsAttempted").GetInt32() != 0)
                throw new InvalidOperationException("Only Default actual WPF Empty/Filled source Search with zero-effect ready facts permits fixed sizing.");
        }
        else
        {
            if (ready.GetProperty("EvidenceKind").GetString() != "ROOT_AUTHORED_NATIVE_METADATA_ADAPTER_NOT_PRODUCT_READY" ||
                ready.GetProperty("ActualFormName").GetString() != "OptionsDialog" || !ready.GetProperty("NoSyntheticUi").GetBoolean() ||
                !QaPath(ready.GetProperty("JobOwnerFile").GetString()!).Equals(jobFile, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Genuine Search native metadata adapter and exact created job required.");
            string runtimeFile = QaPath(ready.GetProperty("SourceRuntimeFile").GetString()!);
            if (new FileInfo(runtimeFile).Length > 1048576 || !Path.GetDirectoryName(runtimeFile)!.Equals(Path.Combine(casePath, "view"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Bounded own view runtime log required.");
            string runtime = File.ReadAllText(runtimeFile);
            if (!runtime.Contains("PID=" + owner.Pid + "; binary=", StringComparison.Ordinal) ||
                !runtime.Contains("binarySha256=9F50671222BE5E041D0E6336084C477DC8893B9B6793F9ABFB4B86F17EFA9803", StringComparison.Ordinal) ||
                !(runtime.Contains("AuthoredState=Empty; ctor=XmlSearchForm()", StringComparison.Ordinal) ||
                  runtime.Contains("AuthoredState=Filled; ctor=XmlSearchForm(string,EnabledFeatures.All)", StringComparison.Ordinal)))
                throw new InvalidOperationException("Pinned genuine binary Empty/Filled Search runtime evidence required.");
        }
    }

    private static SearchNativeSize ObserveSearchSize(bool stable)
    {
        var outer = Observe(stable);
        if (!IsWindowEnabled(Hwnd) || SizingIsIconic(Hwnd) || SizingIsZoomed(Hwnd) || GetWindow(Hwnd, 4) != IntPtr.Zero ||
            root.ControlType.ToString() != "Window" || root.Properties.NativeWindowHandle.Value != owner.WindowHandle || root.IsOffscreen || !root.IsEnabled ||
            GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext()) != 2 || SizingGetDpiForWindow(Hwnd) != 96 || !SizingGetClientRect(Hwnd, out var client))
            throw new InvalidOperationException("Actual normal, unowned Search root/physical observer/DPI96 required.");
        var monitor = SizingMonitorFromWindow(Hwnd, 0);
        var info = new SizingMonitorInfo { Size = (uint)Marshal.SizeOf<SizingMonitorInfo>() };
        if (monitor == IntPtr.Zero || !SizingGetMonitorInfo(monitor, ref info) || SizingGetScaleFactorForMonitor(monitor, out int scale) != 0 || scale != 100)
            throw new InvalidOperationException("Independent actual monitor100 and work area required.");
        var work = Rectangle.FromLTRB(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom);
        if (!work.Contains(outer) || client.Right <= 0 || client.Bottom <= 0 || client.Left != 0 || client.Top != 0)
            throw new InvalidOperationException("Owned Search rectangle must fit the actual monitor work area.");
        return new(outer, client.Right, client.Bottom, 96, monitor.ToInt64(), work, scale, LayoutRuntimeId(root));
    }

    private static void VerifyObservedSearchRoot()
    {
        var allowed = owner.AllowedControls[0];
        var observation = Read<JsonElement>(QaPath(allowed.ObservationFile));
        var age = DateTime.UtcNow - observation.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        var observed = observation.GetProperty("Root");
        if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60) || observation.GetProperty("Pid").GetInt32() != owner.Pid ||
            observation.GetProperty("WindowHandle").GetInt64() != owner.WindowHandle || observed.GetProperty("RuntimeId").GetString() != LayoutRuntimeId(root) ||
            observed.GetProperty("AutomationId").GetString() != owner.ExpectedRootAutomationId || observed.GetProperty("ControlType").GetString() != "Window" ||
            observed.GetProperty("ClassName").GetString() != root.ClassName || observed.GetProperty("Name").GetString() != root.Name || allowed.Name != root.Name)
            throw new InvalidOperationException("Fresh60s exact Search root runtime/name/class observation required.");
        bool wpf = owner.ExpectedRootAutomationId == "Found.Window";
        string[] ids = wpf ? ["Found.Categories", "Found.Options", "Found.Summary", "Found.ClearCriteria", "Found.SaveAs", "Found.Search", "Found.Close"]
            : ["tab", "lv", "searchHTMLRepresentation", "bClear", "bSaveAs", "bSearch", "bCancel"];
        string[] types = ["Tab", "List", wpf ? "List" : "Pane", "Button", "Button", "Button", "Button"];
        for (int i = 0; i < ids.Length; i++)
        {
            var controls = root.FindAllDescendants(cf => cf.ByAutomationId(ids[i]));
            if (controls.Length != 1 || controls[0].ControlType.ToString() != types[i] || !WithinRoot(controls[0]))
                throw new InvalidOperationException("Exact actual source Search control signature required.");
        }
    }

    private static void ResizeFixedSearch()
    {
        VerifyObservedSearchRoot(); RequireClearInputState(request.Command, "BeforeReadOnlyMinTrackQuery", []);
        var before = ObserveSearchSize(true);
        if (before.Outer.Width != 576 || before.Outer.Height != 485 || before.ClientWidth != 560 || before.ClientHeight != 446)
            throw new InvalidOperationException("One fixed resize starts only from actual ordinary576x485/client560x446; no history/retry route.");
        CheckPoint(new POINT { X = before.Outer.Left + before.Outer.Width / 2, Y = before.Outer.Top + before.Outer.Height / 2 }, root);
        if (request.Command == "search-size-minimum")
        {
            var memory = Marshal.AllocHGlobal(Marshal.SizeOf<SizingMinMax>());
            try
            {
                Marshal.StructureToPtr(new SizingMinMax(), memory, false);
                IntPtr sent = SizingSendMessageTimeout(Hwnd, 0x24, UIntPtr.Zero, memory, 0x23, 500, out var result);
                int error = Marshal.GetLastWin32Error();
                var limits = Marshal.PtrToStructure<SizingMinMax>(memory);
                var afterQuery = ObserveSearchSize(true);
                Write("minimum-runtime-query.json", new { Status = "READONLY_WM_GETMINMAXINFO_QUERY_NOT_RESIZE", Message = "WM_GETMINMAXINFO", TimeoutMs = 500,
                    Returned = sent.ToInt64(), MessageResult = result.ToUInt64(), LastWin32ErrorDiagnostic = error,
                    MinimumTrackWidth = limits.MinTrack.X, MinimumTrackHeight = limits.MinTrack.Y, Before = before, After = afterQuery,
                    BoundsDpiPidStartUnchanged = before == afterQuery, SourceExpectedWidth = 528, SourceExpectedHeight = 456 });
                if (sent == IntPtr.Zero || before != afterQuery || limits.MinTrack.X != 528 || limits.MinTrack.Y != 456)
                    throw new InvalidOperationException("Runtime mintrack528x456 was not reliably confirmed; no resize, use getter-only legacy helper evidence.");
            }
            finally { Marshal.FreeHGlobal(memory); }
        }
        int width = request.Command == "search-size-minimum" ? 528 : 1000 + before.Outer.Width - before.ClientWidth;
        int height = request.Command == "search-size-minimum" ? 456 : 600 + before.Outer.Height - before.ClientHeight;
        var expected = new Rectangle(before.Outer.Left, before.Outer.Top, width, height);
        if (!before.WorkArea.Contains(expected)) throw new InvalidOperationException("Fixed profile does not fit current actual work area; no move/maximize fallback.");
        VerifyObservedSearchRoot();
        if (ObserveSearchSize(true) != before) throw new InvalidOperationException("Source Search geometry/DPI/monitor changed before dispatch.");
        CheckPoint(new POINT { X = before.Outer.Left + before.Outer.Width / 2, Y = before.Outer.Top + before.Outer.Height / 2 }, root);
        RequireClearInputState(request.Command, "ImmediatelyBeforeOneSetWindowPos", []);
        Events.Add(new { Action = "FixedSearchResizeAttempted", request.Command, Expected = expected, NoMove = true, NoActivation = true, NoZOrderChange = true, SingleDispatch = true });
        // ASYNCWINDOWPOS avoids an unbounded cross-thread sizing call. Completion is
        // proved below; the return alone is never treated as applied geometry.
        bool accepted = SizingSetWindowPos(Hwnd, IntPtr.Zero, 0, 0, width, height, 0x4216);
        int dispatchError = Marshal.GetLastWin32Error();
        Write("resize-dispatch.json", new { accepted, LastWin32ErrorDiagnostic = dispatchError, Expected = expected, Flags = "ASYNCWINDOWPOS|NOMOVE|NOZORDER|NOOWNERZORDER|NOACTIVATE", Before = before, DispatchCount = 1, NoRetry = true });
        if (!accepted) throw new InvalidOperationException("Fixed nonactivating resize was rejected; no retry.");
        SearchNativeSize? after = null; string? previous = null; int stable = 0;
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (wait.Elapsed < TimeSpan.FromSeconds(3))
        {
            RequireClearInputState(request.Command, "AfterDispatchObservation", []);
            after = ObserveSearchSize(false);
            if (after.Monitor != before.Monitor || after.WorkArea != before.WorkArea || after.RootRuntimeId != before.RootRuntimeId)
                throw new InvalidOperationException("Monitor/work-area/root identity changed after resize; no followup input.");
            string current = JsonSerializer.Serialize(new { after, Controls = SearchSizingControlGeometry() }, Json);
            stable = after.Outer == expected && current == previous ? stable + 1 : after.Outer == expected ? 1 : 0;
            previous = current;
            if (stable >= 3) break;
            Thread.Sleep(60);
        }
        int expectedClientWidth = width - (before.Outer.Width - before.ClientWidth), expectedClientHeight = height - (before.Outer.Height - before.ClientHeight);
        if (stable < 3 || after is null || after.ClientWidth != expectedClientWidth || after.ClientHeight != expectedClientHeight)
            throw new InvalidOperationException("Fixed client/outer geometry did not stabilize in3seconds; incomplete, no retry.");
        // The old rectangle is retired only after the exact requested geometry and
        // source-control samples are independently observed; generic guards stay strict.
        originalBounds = after.Outer;
        CheckPoint(new POINT { X = after.Outer.Left + after.Outer.Width / 2, Y = after.Outer.Top + after.Outer.Height / 2 }, root);
        VerifyObservedSearchRoot(); RequireClearInputState(request.Command, "AfterVerifiedResize", []);
        Write("fixed-search-size.json", new { Status = "FIXED_SOURCE_SEARCH_GEOMETRY_OBSERVED_REQUIRES_CAPTURE", Before = before, After = after,
            StableSamples = stable, ExpectedClientWidth = expectedClientWidth, ExpectedClientHeight = expectedClientHeight,
            GeometryObservationOnlyNotWpfLayoutValidity = true, NoActivationOrZOrderChange = true, SingleDispatch = true, BehavioralOrVisualAcceptance = false });
    }

    private static object[] SearchSizingControlGeometry()
    {
        string[] ids = owner.ExpectedRootAutomationId == "Found.Window" ? ["Found.Categories", "Found.Options", "Found.Summary", "Found.Close"]
            : ["tab", "lv", "searchHTMLRepresentation", "bCancel"];
        return ids.Select(id =>
        {
            var matches = root.FindAllDescendants(cf => cf.ByAutomationId(id));
            if (matches.Length != 1 || !WithinRoot(matches[0])) throw new InvalidOperationException("Unique source geometry anchor required after resize.");
            return (object)new { Id = id, RuntimeId = LayoutRuntimeId(matches[0]), Bounds = matches[0].BoundingRectangle, matches[0].IsOffscreen };
        }).ToArray();
    }
    [StructLayout(LayoutKind.Sequential)] private struct SizingMinMax { public POINT Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }
    [StructLayout(LayoutKind.Sequential)] private struct SizingMonitorInfo { public uint Size; public RECT Monitor, Work; public uint Flags; }
    [DllImport("user32.dll", EntryPoint = "GetClientRect")] private static extern bool SizingGetClientRect(IntPtr hwnd, out RECT rectangle);
    [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")] private static extern uint SizingGetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "IsIconic")] private static extern bool SizingIsIconic(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "IsZoomed")] private static extern bool SizingIsZoomed(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "MonitorFromWindow")] private static extern IntPtr SizingMonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool SizingGetMonitorInfo(IntPtr monitor, ref SizingMonitorInfo info);
    [DllImport("shcore.dll", EntryPoint = "GetScaleFactorForMonitor")] private static extern int SizingGetScaleFactorForMonitor(IntPtr monitor, out int scale);
    [DllImport("user32.dll", EntryPoint = "SetWindowPos", SetLastError = true)] private static extern bool SizingSetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)] private static extern IntPtr SizingSendMessageTimeout(IntPtr hwnd, uint message, UIntPtr wParam, IntPtr lParam, uint flags, uint timeout, out UIntPtr result);
}
