using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DocView.UiAutomation;

/// <summary>Synthetic test surface for the automation client; never opens documents or application connections.</summary>
/// <remarks>The self-test owns this separate process and closes it after checking observable UI state.</remarks>
internal sealed class ProbeWindow : Window
{
    private readonly TextBlock status = new() { Text = "Ready", Margin = new Thickness(0, 12, 0, 12) };
    private int applies;

    /// <summary>Builds named controls for semantic input, native keyboard/mouse and drag checks.</summary>
    internal ProbeWindow()
    {
        Title = "DocView UI automation probe";
        Width = 560; Height = 420; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = "DocView automation test", FontSize = 22 });
        panel.Children.Add(new TextBlock { Text = "Synthetic data only. This is not the DocView application.", Margin = new Thickness(0, 8, 0, 12) });
        var input = new TextBox { Text = "initial", Height = 30 };
        AutomationProperties.SetAutomationId(input, "Input");
        panel.Children.Add(input);
        var apply = new Button { Content = "Apply", Height = 32, Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetAutomationId(apply, "Apply");
        apply.Click += (_, _) => status.Text = $"Applied {++applies}: {input.Text}";
        panel.Children.Add(apply);
        var openChild = new Button { Content = "Open owned scope probe", Height = 24 };
        AutomationProperties.SetAutomationId(openChild, "OpenChild");
        openChild.Click += (_, _) =>
        {
            var child = new Window { Owner = this, Title = "Owned scope probe", Width = 360, Height = 180 };
            AutomationProperties.SetAutomationId(child, "ScopeChild");
            var childInput = new TextBox { Text = "child value" };
            AutomationProperties.SetAutomationId(childInput, "Input");
            child.Content = childInput; child.Show();
        };
        panel.Children.Add(openChild);
        AutomationProperties.SetAutomationId(status, "Status");
        panel.Children.Add(status);
        var drag = new Border { Height = 64, Background = Brushes.LightSteelBlue, Child = new TextBlock { Text = "Drag here", Margin = new Thickness(12) } };
        AutomationProperties.SetAutomationId(drag, "DragArea");
        drag.MouseLeftButtonDown += (_, _) => { drag.CaptureMouse(); status.Text = "Drag started"; };
        drag.MouseLeftButtonUp += (_, _) =>
        {
            if (drag.IsMouseCaptured) { drag.ReleaseMouseCapture(); status.Text = "Drag finished"; }
        };
        panel.Children.Add(drag);
        Content = panel;
    }

    /// <summary>Runs the reproducible tool smoke scenario with UIA assertions and a window-only screenshot.</summary>
    /// <remarks>
    /// Runs on the automation process, not the probe Dispatcher. Polling is limited to five seconds per
    /// assertion and the launcher imposes an outer deadline. Owns and always terminates its probe process.
    /// </remarks>
    internal static object Verify(string? outputPath)
    {
        string screenshot = outputPath ?? Path.Combine(Path.GetTempPath(), $"docview-ui-{Guid.NewGuid():N}.png");
        using var probe = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--probe") { UseShellExecute = false, CreateNoWindow = true })
            ?? throw new InvalidOperationException("Cannot launch the test window.");
        var checks = new List<string>();
        try
        {
            WaitUntil(() => { probe.Refresh(); return probe.MainWindowHandle != IntPtr.Zero; }, "Probe window did not open.");
            var request = new Request { ProcessId = probe.Id, WindowHandle = probe.MainWindowHandle.ToInt64() };
            var root = AutomationElement.FromHandle(probe.MainWindowHandle);
            AutomationElement Element(string id) => WindowDriver.Find(root, request with { AutomationId = id });
            string Status() => Element("Status").Current.Name;
            string Value() => ((ValuePattern)Element("Input").GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
            void Run(Request operation) => WindowDriver.Execute(operation);

            Run(request with { Action = "inspect" }); checks.Add("inspect-named-controls");
            Run(request with { Action = "set-text", AutomationId = "Input", Text = "uia text" });
            WaitUntil(() => Value() == "uia text", "ValuePattern did not update text."); checks.Add("set-text");
            Run(request with { Action = "invoke", AutomationId = "Apply" });
            WaitUntil(() => Status() == "Applied 1: uia text", "InvokePattern did not invoke Apply."); checks.Add("invoke");
            Run(request with { Action = "key", AutomationId = "Input", Key = "CTRL+A" });
            Run(request with { Action = "key", AutomationId = "Input", Key = "BACKSPACE" });
            WaitUntil(() => Value() == "", "Native keyboard did not clear the input."); checks.Add("keyboard");

            NativeMethods.GetWindowRect(probe.MainWindowHandle, out var bounds);
            var button = Element("Apply").Current.BoundingRectangle;
            Run(request with { Action = "click", X = (int)(button.Left + button.Width / 2) - bounds.Left, Y = (int)(button.Top + button.Height / 2) - bounds.Top });
            WaitUntil(() => Status() == "Applied 2: ", "Native mouse did not click Apply."); checks.Add("coordinate-click");
            // Border has no UIA peer; locate the named text child via its parent bounds for the coordinate fallback.
            var drag = WindowDriver.Find(root, request with { Name = "Drag here" }).Current.BoundingRectangle;
            int x = (int)drag.Left + 8 - bounds.Left, y = (int)drag.Top + 8 - bounds.Top;
            Run(request with { Action = "drag", X = x, Y = y, EndX = x + 100, EndY = y });
            WaitUntil(() => Status() == "Drag finished", "Native drag did not finish on the test surface."); checks.Add("coordinate-drag");

            ExpectFailure(() => Run(request with { Action = "move", X = -1, Y = 1 })); checks.Add("reject-outside-window");
            ExpectFailure(() => Run(request with { Action = "invoke", AutomationId = "missing" })); checks.Add("reject-missing-selector");
            ExpectFailure(() => Run(request with { Action = "inspect", ProcessId = 0 })); checks.Add("reject-unrelated-process");
            ExpectFailure(() => Run(request with { Action = "inspect", WindowHandle = 1 })); checks.Add("reject-wrong-window");
            Run(request with { Action = "invoke", AutomationId = "OpenChild" });
            AutomationElement? childWindow = null;
            WaitUntil(() => (childWindow = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "ScopeChild"))) is not null,
                "Owned probe window did not appear.");
            Run(request with { Action = "set-text", AutomationId = "Input", Text = "owner only" });
            WaitUntil(() => Value() == "owner only", "Owner selector crossed a child-window boundary.");
            var childRequest = request with { WindowHandle = childWindow!.Current.NativeWindowHandle };
            var childRoot = AutomationElement.FromHandle(new IntPtr(childRequest.WindowHandle));
            var childInputElement = WindowDriver.Find(childRoot, childRequest with { AutomationId = "Input" });
            if (((ValuePattern)childInputElement.GetCurrentPattern(ValuePattern.Pattern)).Current.Value != "child value")
                throw new InvalidOperationException("Owner action changed the child's duplicate Input.");
            Run(childRequest with { Action = "set-text", AutomationId = "Input", Text = "child only" });
            if (Value() != "owner only") throw new InvalidOperationException("Child action changed owner input.");
            Run(childRequest with { Action = "close" }); checks.Add("owned-child-identical-selector-scope");
            Run(request with { Action = "screenshot", OutputPath = screenshot }); checks.Add("window-screenshot");
            if (new FileInfo(screenshot).Length < 1000) throw new InvalidOperationException("Screenshot is unexpectedly small.");
            Run(request with { Action = "close" });
            WaitUntil(() => probe.HasExited, "Scoped close request did not complete."); checks.Add("scoped-close-completes");
            return new { Scenario = "Synthetic WPF automation smoke", Success = true, Checks = checks, Screenshot = screenshot, UnexpectedDialogs = Array.Empty<string>() };
        }
        finally
        {
            if (!probe.HasExited)
            {
                probe.CloseMainWindow();
                if (!probe.WaitForExit(2000)) { probe.Kill(entireProcessTree: true); probe.WaitForExit(2000); }
            }
        }
    }

    /// <summary>Waits for observable UI completion; fixed sleeps never stand in for an assertion.</summary>
    private static void WaitUntil(Func<bool> predicate, string failure)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (predicate()) return;
            Thread.Sleep(50);
        }
        throw new InvalidOperationException(failure);
    }

    /// <summary>Ensures a malformed target or selector is rejected before any unrelated interaction.</summary>
    private static void ExpectFailure(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException) { return; }
        throw new InvalidOperationException("Expected the invalid operation to be rejected.");
    }
}
