using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static readonly List<object> keyboardEvidence = [];
    private static int keysSent;
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KEYBDINPUT Keyboard;
        [FieldOffset(0)] public MOUSEINPUT Mouse;
    }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

    /// <summary>Sends a finite native key batch only while the exact owned HWND is foreground.</summary>
    private static async Task KeyAsync(Window window, ushort key, bool shift = false)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (GetForegroundWindow() != handle)
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint foregroundProcess);
            File.WriteAllText(Path.Combine(directory, "input-blocked.json"), JsonSerializer.Serialize(new { Scenario = scenario, Stage = "FOREGROUND", ForegroundIsZero = GetForegroundWindow() == IntPtr.Zero, OwnedWindowActive = window.IsActive, ForegroundOwned = foregroundProcess == Environment.ProcessId, KeysSent = keysSent, FocusWithin = window.IsKeyboardFocusWithin }));
            throw new InvalidOperationException("Owned input focus lost.");
        }
        static INPUT Input(ushort key, bool up) => new() { Type = 1, Data = new() { Keyboard = new() { Vk = key, Flags = up ? 2u : 0u } } };
        INPUT[] batch = shift ? [Input(0x10, false), Input(key, false), Input(key, true), Input(0x10, true)] : [Input(key, false), Input(key, true)];
        uint sent = SendInput((uint)batch.Length, batch, Marshal.SizeOf<INPUT>());
        keysSent++;
        if (sent != batch.Length)
        {
            File.WriteAllText(Path.Combine(directory, "input-blocked.json"), JsonSerializer.Serialize(new { Scenario = scenario, Stage = "SEND_INPUT", Sent = sent, Expected = batch.Length, StructSize = Marshal.SizeOf<INPUT>() }));
            throw new InvalidOperationException("Native input rejected.");
        }
        await Task.Delay(20);
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// <summary>Records actual native Tab traversal and WPF UIA peer names; does not invoke mutations or claim screen-reader acceptance.</summary>
    private static async Task AuditKeyboardAsync(Window window)
    {
        window.Activate(); SetForegroundWindow(new WindowInteropHelper(window).Handle);
        await Task.Delay(60);
        if (GetForegroundWindow() != new WindowInteropHelper(window).Handle)
        {
            var ownedHandle = new WindowInteropHelper(window).Handle;
            GetWindowThreadProcessId(ownedHandle, out uint ownedPid);
            if (ownedPid != Environment.ProcessId) throw new InvalidOperationException("UIA foreground identity mismatch.");
            try
            {
                await Task.Run(() => System.Windows.Automation.AutomationElement.FromHandle(ownedHandle).SetFocus()).WaitAsync(TimeSpan.FromSeconds(1));
                await Task.Delay(60);
            }
            catch (Exception error) when (error is InvalidOperationException or System.Windows.Automation.ElementNotAvailableException or TimeoutException) { }
        }
        if (GetForegroundWindow() != new WindowInteropHelper(window).Handle && window.WindowStyle != WindowStyle.None && window.IsEnabled)
        {
            // Same owned-window minimize/restore fallback as the established UIA driver.
            // No foreground-lock changes or attachment to a foreign input queue.
            var prior = window.WindowState;
            window.WindowState = WindowState.Minimized;
            await Task.Delay(100);
            window.WindowState = prior == WindowState.Minimized ? WindowState.Normal : prior;
            window.Activate(); SetForegroundWindow(new WindowInteropHelper(window).Handle);
            for (int attempt = 0; attempt < 20 && GetForegroundWindow() != new WindowInteropHelper(window).Handle; attempt++) await Task.Delay(25);
        }
        if (GetForegroundWindow() != new WindowInteropHelper(window).Handle && window.Owner is { IsEnabled: true } owner)
        {
            // Restoring an owned child alone can leave its visible fixture owner foreground.
            // Both managed Window instances belong to this same test process.
            var prior = owner.WindowState;
            owner.WindowState = WindowState.Minimized;
            await Task.Delay(100);
            owner.WindowState = prior == WindowState.Minimized ? WindowState.Normal : prior;
            owner.Activate();
            window.Activate();
            SetForegroundWindow(new WindowInteropHelper(window).Handle);
            await Task.Delay(100);
        }
        bool nativeAvailable = GetForegroundWindow() == new WindowInteropHelper(window).Handle;
        var root = (FrameworkElement)window.Content;
        var controls = Descendants(root).OfType<Control>().Where(x => x.IsVisible && x.Focusable && x.IsTabStop).ToArray();
        var first = controls.FirstOrDefault(x => x.IsEnabled);
        if (window.GetType().Name is "EditorAnnotationWindow" or "EditorAnnotationGroupsWindow")
            foreach (var choice in controls.OfType<ComboBox>().Where(x => x.Items.Count > 0 && x.Items[0] is ComboBoxItem))
            {
                if (choice.SelectedIndex < 0 || choice.SelectionBoxItem is not string { Length: > 0 })
                    throw new InvalidOperationException("Localized combo lost its selected caption/value.");
            }
        first?.Focus();
        var routes = new List<object>();
        foreach (bool reverse in new[] { false, true })
        {
            var seen = new HashSet<IInputElement>();
            for (int step = 0; step < 96; step++)
            {
                if (nativeAvailable) await KeyAsync(window, 0x09, reverse);
                else
                {
                    (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(reverse ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }
                var focused = Keyboard.FocusedElement;
                if (focused is null || !seen.Add(focused)) break;
                if (focused is not FrameworkElement element) continue;
                if (!element.IsEnabled || !element.IsVisible || !window.IsKeyboardFocusWithin)
                    throw new InvalidOperationException("Focus escaped an enabled visible owned element.");
                var named = element;
                while (AutomationProperties.GetAutomationId(named).Length == 0 && named.Parent is FrameworkElement parent && parent != window) named = parent;
                routes.Add(new { Reverse = reverse, Step = step, Id = AutomationProperties.GetAutomationId(named), Type = element.GetType().Name, element.IsKeyboardFocused });
            }
        }
        var interactions = new List<object>();
        if (nativeAvailable)
        {
            if (window.GetType().Name == "SimilarDocumentsWindow")
            {
                var grid = Descendants(root).OfType<DataGrid>().Single();
                if (grid.Items.Count == 0) throw new InvalidOperationException("Loaded grid fixture is empty.");
                grid.SelectedIndex = 0;
                grid.ScrollIntoView(grid.Items[0]);
                grid.UpdateLayout();
                var cell = Descendants(grid).OfType<DataGridCell>().First(x => x.IsVisible);
                cell.Focus();
                await KeyAsync(window, 0x28);
                await KeyAsync(window, 0x26);
                await KeyAsync(window, 0x0D);
                bool retained = window.IsVisible && grid.SelectedIndex >= 0;
                interactions.Add(new { Key = "Down/Up/Enter", Context = "Read-only grid", Passed = retained });
                if (!retained) throw new InvalidOperationException("Grid navigation unexpectedly invoked dialog action.");
            }
            var messageScroll = controls.OfType<ScrollViewer>().FirstOrDefault(x => x.IsEnabled && x.Content is TextBlock && x.ScrollableHeight > 0);
            if (messageScroll is not null)
            {
                messageScroll.Focus();
                for (int page = 0; page < 16 && messageScroll.VerticalOffset < messageScroll.ScrollableHeight - 0.5; page++) await KeyAsync(window, 0x22);
                bool endReached = messageScroll.VerticalOffset >= messageScroll.ScrollableHeight - 0.5;
                for (int page = 0; page < 16 && messageScroll.VerticalOffset > 0.5; page++) await KeyAsync(window, 0x21);
                interactions.Add(new { Key = "PageDown/PageUp", Context = "Long explanation", Passed = endReached && messageScroll.VerticalOffset < 0.5 });
                if (!endReached) throw new InvalidOperationException("Long explanation cannot be read by keyboard.");
            }
            var multiline = controls.OfType<TextBox>().FirstOrDefault(x => x.IsEnabled && !x.IsReadOnly && x.AcceptsReturn && (x.MaxLength == 0 || x.Text.Length + 2 <= x.MaxLength));
            if (multiline is not null)
            {
                string before = multiline.Text; multiline.Focus(); multiline.CaretIndex = before.Length;
                await KeyAsync(window, 0x0D);
                bool stayed = window.IsVisible && multiline.Text.Length > before.Length;
                interactions.Add(new { Key = "Enter", Context = "Multiline", Passed = stayed });
                multiline.SetCurrentValue(TextBox.TextProperty, before);
                if (!stayed) throw new InvalidOperationException("Multiline Enter failed.");
            }
            var date = Descendants(root).OfType<DatePicker>().FirstOrDefault(x => x.IsEnabled && x.IsVisible);
            if (date is not null && window.GetType().Name == "DocumentSaveWindow")
            {
                date.Focus(); date.IsDropDownOpen = true;
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                bool opened = date.IsDropDownOpen; await KeyAsync(window, 0x1B);
                bool dismissed = opened && !date.IsDropDownOpen && window.IsVisible && date.IsKeyboardFocusWithin;
                interactions.Add(new { Key = "Escape", Context = "DatePicker calendar (owned programmatic open)", Passed = dismissed });
                if (!dismissed) throw new InvalidOperationException("Calendar Escape dismissed its dialog or failed to restore focus.");
            }
            var combo = controls.OfType<ComboBox>().FirstOrDefault(x => x.IsEnabled);
            if (combo is not null)
            {
                combo.Focus(); await KeyAsync(window, 0x73); // F4 opens the real native-backed popup.
                bool opened = combo.IsDropDownOpen;
                await KeyAsync(window, 0x1B);
                bool dismissed = opened && !combo.IsDropDownOpen && window.IsVisible && combo.IsKeyboardFocusWithin;
                interactions.Add(new { Key = "F4/Escape", Context = "Combo popup", Passed = dismissed });
                if (!dismissed) throw new InvalidOperationException("Combo Escape dismissed its dialog or failed to close popup.");
                if (window.GetType().Name is "DocumentSaveWindow" or "DocumentRenditionSaveWindow" or "EditorAnnotationWindow" or "EditorAnnotationGroupsWindow" or "FormPrintWindow")
                {
                    await KeyAsync(window, 0x1B);
                    for (int attempt = 0; window.IsVisible && attempt < 100; attempt++) await Task.Delay(20);
                    interactions.Add(new { Key = "Escape (second)", Context = "Dialog cancel", Passed = !window.IsVisible });
                    if (window.IsVisible) throw new InvalidOperationException("Second Escape failed to close the dialog.");
                }
            }
            if (window.GetType().Name is "SearchChoiceWindow" or "CatalogPreferencesWindow" or "SearchTextWindow")
            {
                var check = controls.OfType<CheckBox>().FirstOrDefault(x => x.IsEnabled);
                if (check is not null)
                {
                    bool? before = check.IsChecked; check.Focus(); await KeyAsync(window, 0x20);
                    bool toggled = check.IsChecked != before;
                    await KeyAsync(window, 0x20);
                    interactions.Add(new { Key = "Space", Context = "Checkbox", Passed = toggled && check.IsChecked == before });
                    if (!toggled || check.IsChecked != before) throw new InvalidOperationException("Checkbox Space failed.");
                }
                var radio = controls.OfType<RadioButton>().FirstOrDefault(x => x.IsEnabled);
                if (radio is not null)
                {
                    radio.Focus(); await KeyAsync(window, 0x27); // Group navigation, with no action invocation.
                    bool inGroup = Keyboard.FocusedElement is RadioButton;
                    if (inGroup) await KeyAsync(window, 0x20);
                    inGroup &= Keyboard.FocusedElement is RadioButton { IsChecked: true };
                    interactions.Add(new { Key = "Right/Space", Context = "Radio group", Passed = inGroup, FocusedType = Keyboard.FocusedElement?.GetType().Name, FocusedId = Keyboard.FocusedElement is DependencyObject focusedRadio ? AutomationProperties.GetAutomationId(focusedRadio) : "" });
                    // Keep the observed navigation failure as a finding and continue the other forms.
                }
            }
        }
        // Keyboard actions may rebuild row templates; audit the current tree, not detached controls.
        var peers = Descendants(root).OfType<Control>().Where(x => x.IsVisible && x.Focusable && x.IsTabStop).Select(control =>
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(control);
            return new
            {
                Id = AutomationProperties.GetAutomationId(control),
                Type = control.GetType().Name,
                Name = peer?.GetName() ?? "",
                HasAutomationPeer = peer is not null,
                AttachedName = AutomationProperties.GetName(control),
                control.IsEnabled,
                control.IsTabStop,
                UiaEnabled = peer?.IsEnabled(),
                ControlType = peer?.GetAutomationControlType().ToString(),
                LabeledBy = AutomationProperties.GetLabeledBy(control) is { } label ? AutomationProperties.GetAutomationId(label) : ""
            };
        }).ToArray();
        keyboardEvidence.Add(new
        {
            View = window.GetType().Name,
            Scenario = scenario,
            NativeKeys = nativeAvailable,
            NativeStatus = nativeAvailable ? "EXECUTED" : "BLOCKED_ENV_FOREGROUND_UNAVAILABLE",
            Routes = routes,
            Interactions = interactions,
            Peers = peers,
            ScreenReader = false,
            Scrolls = Descendants(root).OfType<ScrollViewer>().Where(x => x.Content is TextBlock).Select(x => new { Id = AutomationProperties.GetAutomationId(x), x.ScrollableHeight, x.ViewportHeight, x.ExtentHeight, x.IsTabStop, x.Focusable }).ToArray()
        });
        File.WriteAllText(Path.Combine(directory, "keyboard-evidence.json"), JsonSerializer.Serialize(keyboardEvidence));
        if (verifyNames && peers.Any(x => x.Id.Length > 0 && !x.Id.StartsWith("PART_", StringComparison.Ordinal) && x.Name.Length == 0))
            throw new InvalidDataException("An identified focusable control has no accessible name.");
        if (verifyNames && peers.Any(x => x.Id.Length > 0 && x.Name is "←" or "→" or "↑" or "↓" or "…" or "..."))
            throw new InvalidDataException("An identified icon-only action has no purpose in its accessible name.");
        first?.Focus();
    }
}
