using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using FlaUI.Core.AutomationElements;

internal static partial class Program
{
    private static bool SearchHorizontalScrollInput => request.Command is "search-hscroll-hover-thumb" or "search-hscroll-drag-right10" or "search-hscroll-to-end100";

    private static void ValidateSearchHorizontalScrollRequest()
    {
        if (!SearchHorizontalScrollInput) return;
        if (owner.Scenario != "Search" || ChildMode || owner.ExpectedRootAutomationId != "Found.Window" || request.AutomationId != "Found.Options" ||
            request.Role != "search-hscroll" || request.Key.Length != 0 || owner.ParameterSubmenuWindowHandle != 0 || owner.ChoicePopupWindowHandle != 0 ||
            owner.ToolbarOverflowWindowHandle != 0 || owner.ToolbarZoomDropdownWindowHandle != 0 || owner.AllowedControls.Length != 1 ||
            owner.AllowedControls[0].AutomationId != "Found.Options" || owner.AllowedControls[0].Role != "search-hscroll" || owner.AllowedControls[0].ControlType != "List")
            throw new InvalidOperationException("Only fixed Search horizontal scroll on the exact parent Found.Options; no child, popup, key, percentage or coordinate authority.");
    }
    private static void VerifySearchHorizontalScrollFixture(JsonElement ready)
    {
        if (target.ProcessName != "FixtureHost") throw new InvalidOperationException("Only the actual created WPF Search fixture admits this physical drag slice.");
        VerifySearchSizingFixture(ready); // Existing created job/start/image/Default Search/zero-effects proof.
        var search = ready.GetProperty("SearchFixture");
        if (search.GetProperty("State").GetString() != "Empty" || search.GetProperty("SelectedCriteriaCount").GetInt32() != 0 ||
            search.GetProperty("CriteriaCategory").GetInt32() != 0 || search.GetProperty("ProviderReads").GetInt32() != 0)
            throw new InvalidOperationException("Only the explicitly authored Empty/category0/no-query Search scene is admitted.");
    }
    private static AutomationElement SearchScrollList()
    {
        var nodes = root.FindAllDescendants(cf => cf.ByAutomationId("Found.Options"));
        if (nodes.Length != 1 || nodes[0].ControlType.ToString() != "List" || !WithinRoot(nodes[0]) || !nodes[0].IsEnabled || nodes[0].IsOffscreen)
            throw new InvalidOperationException("One actual visible enabled owned Found.Options List required.");
        var allowed = owner.AllowedControls[0]; var observed = Read<JsonElement>(QaPath(allowed.ObservationFile));
        var age = DateTime.UtcNow - observed.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        var matches = observed.GetProperty("Nodes").EnumerateArray().Where(node => node.GetProperty("AutomationId").GetString() == "Found.Options").ToArray();
        if (age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60) || observed.GetProperty("Pid").GetInt32() != owner.Pid ||
            observed.GetProperty("WindowHandle").GetInt64() != owner.WindowHandle || matches.Length != 1 ||
            matches[0].GetProperty("RuntimeId").GetString() != LayoutRuntimeId(nodes[0]) || matches[0].GetProperty("Name").GetString() != nodes[0].Name ||
            allowed.Name != nodes[0].Name || matches[0].GetProperty("ClassName").GetString() != nodes[0].ClassName || matches[0].GetProperty("ControlType").GetString() != "List")
            throw new InvalidOperationException("Fresh60s exact owned List runtime/name/class observation required.");
        return nodes[0];
    }
    private static string SearchScrollView()
    {
        string view = Path.GetDirectoryName(QaPath(owner.ReadyFile))!;
        if (Path.GetFileName(view) != "view") throw new InvalidOperationException("Fixed own view/ready.json protocol required.");
        return view;
    }
    private static JsonElement SearchScrollPublicFacts(int sample)
    {
        string file = Path.Combine(SearchScrollView(), $"observe-search-layout-{sample}.json");
        if (new FileInfo(file).Length > 262144) throw new InvalidOperationException("Public scrollbar observation exceeded256KiB.");
        var observation = Read<JsonElement>(QaPath(file)); var age = DateTime.UtcNow - observation.GetProperty("ObservedUtc").GetDateTime().ToUniversalTime();
        if (observation.GetProperty("Status").GetString() != "PUBLIC_SEARCH_LAYOUT_STABLE_OBSERVATION_NOT_ACCEPTANCE" ||
            observation.GetProperty("Pid").GetInt32() != owner.Pid || observation.GetProperty("WindowHandle").GetInt64() != owner.WindowHandle ||
            observation.GetProperty("ProcessStartedUtc").GetDateTime().ToUniversalTime() != owner.ProcessStartedUtc.ToUniversalTime() ||
            observation.GetProperty("State").GetString() != "Empty" || observation.GetProperty("Sample").GetInt32() != sample ||
            observation.GetProperty("StableSamples").GetInt32() < 3 || !observation.GetProperty("PublicGettersOnly").GetBoolean() ||
            !observation.GetProperty("NoPrivateReflection").GetBoolean() || age < TimeSpan.Zero || age > TimeSpan.FromSeconds(60))
            throw new InvalidOperationException("Fresh actual stable public scrollbar witness of this exact owned Empty window required.");
        var facts = observation.GetProperty("Facts"); var viewer = facts.GetProperty("ScrollViewer"); var bar = facts.GetProperty("Bar");
        if (viewer.GetProperty("ViewportWidth").GetDouble() != 508 || viewer.GetProperty("ExtentWidth").GetDouble() != 556 ||
            viewer.GetProperty("ScrollableWidth").GetDouble() != 48 || viewer.GetProperty("HorizontalOffset").GetDouble() != 0 ||
            viewer.GetProperty("ComputedHorizontalVisibility").GetString() != "Visible" || !bar.GetProperty("Geometry").GetProperty("IsEnabled").GetBoolean() ||
            !bar.GetProperty("Geometry").GetProperty("IsVisible").GetBoolean() || bar.GetProperty("Minimum").GetDouble() != 0 ||
            bar.GetProperty("Maximum").GetDouble() != 48 || bar.GetProperty("Value").GetDouble() != 0 || bar.GetProperty("ViewportSize").GetDouble() != 508)
            throw new InvalidOperationException("Exact initial508/556/range48/offset0 enabled horizontal scrollbar witness required.");
        return facts;
    }
    private static RectangleF SearchScrollRectangle(JsonElement geometry)
    {
        var r = geometry.GetProperty("BoundsWindowDip");
        float x = r.GetProperty("X").GetSingle(), y = r.GetProperty("Y").GetSingle(), w = r.GetProperty("Width").GetSingle(), h = r.GetProperty("Height").GetSingle();
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(w) || !float.IsFinite(h) || w <= 0 || h <= 0)
            throw new InvalidOperationException("Finite positive actual public scrollbar geometry required.");
        return new(x, y, w, h);
    }
    private static POINT SearchScrollScreenPoint(float x, float y)
    {
        var origin = new POINT(); if (!SearchScrollClientToScreen(Hwnd, ref origin)) throw new InvalidOperationException("Actual owned client origin unavailable.");
        return new POINT { X = origin.X + (int)Math.Round(x), Y = origin.Y + (int)Math.Round(y) };
    }
    private static void ObserveSearchScrollPattern(AutomationElement list, string phase)
    {
        if (!list.Patterns.Scroll.IsSupported) { Write("scroll-pattern-" + phase + ".json", new { Supported = false, ReadOnly = true }); return; }
        var scroll = list.Patterns.Scroll.Pattern;
        Write("scroll-pattern-" + phase + ".json", new { Supported = true, ReadOnly = true,
            HorizontalScrollable = scroll.HorizontallyScrollable.Value, HorizontalPercent = scroll.HorizontalScrollPercent.Value,
            HorizontalViewSize = scroll.HorizontalViewSize.Value, NoSetterInvokedByThisObservation = true });
    }
    private static bool SearchScrollThumbPeer(POINT point, RectangleF thumb)
    {
        var expectedTopLeft = SearchScrollScreenPoint(thumb.Left, thumb.Top);
        var current = automation.FromPoint(new Point(point.X, point.Y));
        for (int depth = 0; current is not null && depth < 24; depth++)
        {
            if (current.Properties.ProcessId.ValueOrDefault != owner.Pid) return false;
            var bounds = current.BoundingRectangle;
            if (current.ControlType.ToString() == "Thumb")
            {
                if (!current.IsEnabled || current.IsOffscreen || !WithinRoot(current) || Math.Abs(bounds.Left - expectedTopLeft.X) > 1 ||
                    Math.Abs(bounds.Top - expectedTopLeft.Y) > 1 || Math.Abs(bounds.Width - thumb.Width) > 1 || Math.Abs(bounds.Height - thumb.Height) > 1)
                    throw new InvalidOperationException("Actual raw Thumb peer is disabled/offscreen or differs from the fresh source witness; no public-witness fallback.");
                return true;
            }
            current = automation.TreeWalkerFactory.GetRawViewWalker().GetParent(current);
        }
        return false;
    }
    private static void SearchHorizontalScrollAction()
    {
        bool drag = request.Command == "search-hscroll-drag-right10";
        var native = ObserveSearchSize(true);
        if (native.Outer.Width != 528 || native.Outer.Height != 456 || native.ClientWidth != 512 || native.ClientHeight != 417)
            throw new InvalidOperationException("Only actual physical100 minimum528x456/client512x417 admits scrollbar hover/drag.");
        var list = SearchScrollList(); var listBounds = list.BoundingRectangle; var facts = SearchScrollPublicFacts(drag ? 2 : 1);
        var thumbFacts = facts.GetProperty("Thumb"); var thumbGeometry = thumbFacts.GetProperty("Geometry");
        var thumb = SearchScrollRectangle(thumbGeometry); var track = SearchScrollRectangle(facts.GetProperty("Track").GetProperty("Geometry"));
        var bar = SearchScrollRectangle(facts.GetProperty("Bar").GetProperty("Geometry"));
        if (!track.Contains(thumb) || !bar.Contains(track)) throw new InvalidOperationException("Actual thumb/track must remain nested in the actual source horizontal bar.");
        var start = SearchScrollScreenPoint(thumb.Left + thumb.Width / 2, thumb.Top + thumb.Height / 2);
        var end = new POINT { X = start.X + 10, Y = start.Y };
        var endLogical = new PointF(thumb.Left + thumb.Width / 2 + 10, thumb.Top + thumb.Height / 2);
        if (!thumb.Contains(endLogical) || !track.Contains(endLogical) || !originalBounds.Contains(start.X, start.Y) || !originalBounds.Contains(end.X, end.Y))
            throw new InvalidOperationException("Fixed10physical-pixel endpoint must remain within actual thumb/track/root.");
        void Validate(bool cursorAtStart)
        {
            if (ObserveSearchSize(true) != native || SearchScrollList().BoundingRectangle != listBounds)
                throw new InvalidOperationException("Owned Search geometry/monitor/list changed before scrollbar input.");
            CheckPoint(start, list); CheckPoint(end, list);
            if (cursorAtStart && (!GetCursorPos(out var cursor) || cursor.X != start.X || cursor.Y != start.Y)) throw new InvalidOperationException("Cursor left the fixed actual thumb start.");
            if (drag && cursorAtStart && !SearchScrollThumbPeer(start, thumb))
            {
                Write("drag-hit-proof.json", new { RawThumbPeerMatched = false, InputBlocked = true, NoPublicWitnessOnlyFallback = true });
                throw new InvalidOperationException("Current exact raw Thumb peer required before down; public witness alone never authorizes drag.");
            }
        }
        if (drag)
        {
            var tg = facts.GetProperty("Track").GetProperty("Geometry"); var bg = facts.GetProperty("Bar").GetProperty("Geometry");
            var mouse = facts.GetProperty("MouseWindowDip");
            if (!tg.GetProperty("IsEnabled").GetBoolean() || !thumbGeometry.GetProperty("IsEnabled").GetBoolean() ||
                !thumbGeometry.GetProperty("IsMouseOver").GetBoolean() || !bg.GetProperty("IsMouseOver").GetBoolean() ||
                thumbFacts.GetProperty("IsDragging").GetBoolean() || thumbGeometry.GetProperty("IsMouseCaptured").GetBoolean() ||
                !facts.GetProperty("MouseDirectlyOverObservedWindow").GetBoolean() ||
                Math.Abs(mouse.GetProperty("X").GetDouble() - Math.Round(thumb.Left + thumb.Width / 2)) > .51 ||
                Math.Abs(mouse.GetProperty("Y").GetDouble() - Math.Round(thumb.Top + thumb.Height / 2)) > .51)
                throw new InvalidOperationException("Fresh hover witness must show the actual enabled hot thumb/track at the exact source-derived pointer before down; no forced enable.");
            Validate(true);
            bool rawPeer = SearchScrollThumbPeer(start, thumb);
            Write("drag-hit-proof.json", new { RawThumbPeerMatched = rawPeer, FreshPublicHoverWitnessRequiredAndVerified = true,
                NativeRootAndExactFoundOptionsPointVerified = true, Start = new { start.X, start.Y }, End = new { end.X, end.Y } });
            if (!rawPeer) throw new InvalidOperationException("Exact raw Thumb peer absent; no drag input or fallback.");
        }
        else Validate(false); // Child disabled by the stock hover gate is allowed only for this move, never a down.
        ObserveSearchScrollPattern(list, "before");
        string marker = Path.Combine(SearchScrollView(), request.Command + ".dispatch.json");
        using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            JsonSerializer.Serialize(stream, new { owner.Pid, owner.WindowHandle, owner.ProcessStartedUtc, request.Command, AttemptedUtc = DateTime.UtcNow, SingleDispatchNoRetry = true });
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        if (vw <= 1 || vh <= 1) throw new InvalidOperationException("Virtual desktop geometry unavailable.");
        INPUT Move(POINT point) => Mouse((int)Math.Round((point.X - vx) * 65535d / (vw - 1)), (int)Math.Round((point.Y - vy) * 65535d / (vh - 1)), 0xC001);
        if (!drag) Send([Move(start)], "search-hscroll-hover-thumb", () => Validate(false));
        else Send([Mouse(0, 0, 2), Move(end), Mouse(0, 0, 4)], "search-hscroll-drag-right10", () => Validate(true));
        ObserveSearchScrollPattern(list, "after");
        Write("search-hscroll-dispatch.json", new { request.Command, owner.Pid, owner.WindowHandle, owner.ProcessStartedUtc,
            Start = new { start.X, start.Y }, End = drag ? new { end.X, end.Y } : null, PhysicalPixelDelta = drag ? 10 : 0,
            NoRetryOrReverse = true, NoControlStateSetterOrSemanticScroll = true,
            NextStep = drag ? "Root requests fixed public observation3 and verifies actual offset>0<=48, same extent/viewport and moved thumb, then closes own fixture." : "Root requests fixed public observation2 after stock hover gate activates; no down until fresh actual hot/enabled thumb witness.",
            BehaviorOrVisualAcceptance = false, ObservedUtc = DateTime.UtcNow });
    }

    private static void SearchHorizontalScrollToEnd()
    {
        var native = ObserveSearchSize(true);
        if (native.Outer.Width != 528 || native.Outer.Height != 456 || native.ClientWidth != 512 || native.ClientHeight != 417)
            throw new InvalidOperationException("Fixed semantic scrolling requires actual physical100 minimum Empty Search.");
        var list = SearchScrollList(); var bounds = list.BoundingRectangle; SearchScrollPublicFacts(1);
        if (!list.Patterns.Scroll.IsSupported) throw new InvalidOperationException("Actual Found.Options ScrollPattern unsupported; no alternate input route.");
        var pattern = list.Patterns.Scroll.Pattern;
        void BeforeDispatch()
        {
            RequireFocus();
            if (ObserveSearchSize(true) != native || SearchScrollList().BoundingRectangle != bounds)
                throw new InvalidOperationException("Owned source geometry/identity changed before semantic scroll.");
            CheckPoint(new POINT { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 }, list);
            SearchScrollPublicFacts(1);
            if (!pattern.HorizontallyScrollable.Value || pattern.HorizontalScrollPercent.Value != 0 ||
                Math.Abs(pattern.HorizontalViewSize.Value - 508d / 556 * 100) > .000001)
                throw new InvalidOperationException("Current actual horizontal scrollability/start0/view508of556 required; no caller percentage.");
        }
        RequireClearInputState(request.Command, "BeforeSemanticTargetValidation", []); BeforeDispatch();
        ObserveSearchScrollPattern(list, "before");
        using (var marker = new FileStream(Path.Combine(SearchScrollView(), request.Command + ".dispatch.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            JsonSerializer.Serialize(marker, new { owner.Pid, owner.WindowHandle, owner.ProcessStartedUtc, request.Command,
                HorizontalPercent = 100, VerticalPercent = -1, AttemptedUtc = DateTime.UtcNow, SingleDispatchNoRetry = true, ThumbDrag = "NOT_RUN" });
        BeforeDispatch(); RequireClearInputState(request.Command, "ImmediatelyBeforeOneSetScrollPercent", []);
        Events.Add(new { Action = "FixedSemanticScrollAttempted", HorizontalPercent = 100, VerticalNoScroll = -1, ThumbDrag = "NOT_RUN" });
        pattern.SetScrollPercent(100, -1); // UIA NoScroll=-1 leaves the vertical axis untouched.
        RequireClearInputState(request.Command, "AfterSemanticDispatch", []);
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (pattern.HorizontalScrollPercent.Value != 100 && wait.ElapsedMilliseconds < 1000)
        { Observe(true); Thread.Sleep(60); } // Read-only completion polling; the setter is never repeated.
        if (pattern.HorizontalScrollPercent.Value != 100 || !pattern.HorizontallyScrollable.Value ||
            Math.Abs(pattern.HorizontalViewSize.Value - 508d / 556 * 100) > .000001)
            throw new InvalidOperationException("UIA horizontal100 corroboration incomplete; no retry/reverse.");
        ObserveSearchSize(true); ObserveSearchScrollPattern(list, "after");
        Write("search-hscroll-semantic-dispatch.json", new { Status = "FUNCTIONAL_UIA_HSCROLL_ONLY", request.Command, owner.Pid, owner.WindowHandle,
            owner.ProcessStartedUtc, SetScrollPercentCalls = 1, HorizontalPercent = 100, VerticalNoScroll = -1, ThumbDrag = "NOT_RUN",
            NoRetryOrReverse = true, NoPhysicalMouseInput = true, RequiresFreshPublicObservation2Offset48 = true, FullBehaviorOrVisualAcceptance = false, ObservedUtc = DateTime.UtcNow });
    }
    [DllImport("user32.dll", EntryPoint = "ClientToScreen")] private static extern bool SearchScrollClientToScreen(IntPtr hwnd, ref POINT point);
}
