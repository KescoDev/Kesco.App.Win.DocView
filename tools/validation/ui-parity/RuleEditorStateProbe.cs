using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Loads the committed rule View unchanged in a synthetic host with one controllable read barrier.</summary>
/// <remarks>Test-only dependency injection exercises real controller busy and real owned lookup states.
/// No product fields, handlers or bindings are replaced. The parent supervises this entire child process tree;
/// every handshake is finite, cancellation releases the read, and normal completion drains all owners.</remarks>
internal static class RuleEditorStateProbe
{
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rectangle);

    [STAThread]
    private static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var archive = new SimulatedArchiveReader();
        using var catalog = CatalogDemo.Create(archive);
        var reader = new HeldReader();
        var service = new FolderRuleService(reader, archive, archive, NullLogger<FolderRuleService>.Instance);
        var model = new FolderRulesViewModel(new(1, 11), "Синтетическая папка", service,
            new ArchiveBrowser(archive, NullLogger<ArchiveBrowser>.Instance));
        var draft = model.BeginEdit(); draft.Name = "Синтетическое правило";
        Func<LookupKind, string, LookupViewModel> lookup = (kind, value) => new(
            new CatalogBrowser(catalog, catalog, catalog, catalog, NullLogger<CatalogBrowser>.Instance), kind, value);
        Func<Window, string, CancellationToken, Task<DocumentDetails?>> document = (_, _, _) => Task.FromResult<DocumentDetails?>(null);
        var type = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll"))
            .GetType("DocView.Presentation.Wpf.FolderRuleEditorWindow", true)!;
        var window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
            null, [model, draft, lookup, document], null)!;
        window.ContentRendered += async (_, _) =>
        {
            try
            {
                var name = Find<TextBox>(window, "FolderRule.Name");
                Require(BindingOperations.GetBindingBase(name, UIElement.IsEnabledProperty) is null, "No name enabled binding");
                Require(name.IsEnabled && Find<Button>(window, "FolderRule.Save").IsEnabled, "Idle enabled");
                await Phase("idle", window);
                Task busy = model.LoadAsync();
                Require(model.IsBusy && !name.IsEnabled && !Find<RadioButton>(window, "FolderRule.Mode.Received").IsEnabled,
                    "Real controller busy disables name and direction");
                Require(!Find<Button>(window, "FolderRule.Save").IsEnabled && Find<Button>(window, "FolderRule.Cancel").IsEnabled,
                    "Busy retains original save/cancel policy");
                await Phase("busy", window); reader.Release.TrySetResult(); await busy.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!model.IsBusy && name.IsEnabled, "Read completion restores name");
                Find<Button>(window, "FolderRule.Choose.SenderId").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var chooser = window.OwnedWindows.Cast<Window>().Single();
                Require(AutomationProperties.GetAutomationId(chooser) == "Lookup.Window" && !name.IsEnabled,
                    "Actual owned lookup disables name");
                Require(!Find<Button>(window, "FolderRule.Save").IsEnabled && !Find<CheckBox>(window, "FolderRule.Condition.SenderId").IsEnabled,
                    "Chooser disables save and conditions");
                await Phase("chooser", window, chooser);
                Find<Button>(chooser, "Lookup.Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var watch = Stopwatch.StartNew();
                while (!name.IsEnabled && watch.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(25);
                Require(name.IsEnabled && !window.OwnedWindows.Cast<Window>().Any(), "Chooser drains and restores inherited state");
                await Phase("restored", window);
                window.Close(); await model.DisposeAsync();
                File.WriteAllText(Path.Combine(args[0], "probe-result.json"), JsonSerializer.Serialize(new
                { Success = true, ActualControllerBusy = true, ActualOwnedLookup = true, ProductViewUnmodified = true, SqlUsed = false }));
                app.Shutdown(0);
            }
            catch (Exception error)
            {
                reader.Release.TrySetResult(); await model.DisposeAsync();
                File.WriteAllText(Path.Combine(args[0], "probe-result.json"), JsonSerializer.Serialize(new
                { Success = false, FailureType = error.GetType().Name }));
                app.Shutdown(1);
            }
        };
        window.Show(); return app.Run();

        async Task Phase(string phase, Window view, Window? chooser = null)
        {
            var handle = new WindowInteropHelper(view).Handle;
            Require(GetClientRect(handle, out var client), "Owned client rectangle measured");
            File.WriteAllText(Path.Combine(args[0], phase + ".ready.json"), JsonSerializer.Serialize(new
            {
                Phase = phase,
                WindowHandle = handle.ToInt64(),
                ChooserHandle = chooser is null ? 0 : new WindowInteropHelper(chooser).Handle.ToInt64(),
                NativeDpi = GetDpiForWindow(handle),
                ClientWidth = client.Right - client.Left,
                ClientHeight = client.Bottom - client.Top,
                NameEnabled = Find<TextBox>(view, "FolderRule.Name").IsEnabled,
                Busy = model.IsBusy,
                Data = "synthetic injected dependencies; unchanged product view"
            }));
            var watch = Stopwatch.StartNew();
            while (!File.Exists(Path.Combine(args[0], phase + ".release")))
            { if (watch.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException(); await Task.Delay(25); }
        }
    }

    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject
    {
        if (root is T match && AutomationProperties.GetAutomationId(match) == id) return match;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        { try { return Find<T>(child, id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(id);
    }
    private static void Require(bool value, string contract) { if (!value) throw new InvalidOperationException(contract); }

    /// <summary>A single cancellable read, released explicitly by the test; never writes or contacts SQL.</summary>
    private sealed class HeldReader : IFolderRuleReader
    {
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<FolderRulePage?> ReadAsync(WorkFolderKey destination, PageRequest page, CancellationToken token)
        { await Release.Task.WaitAsync(token); return new([], false); }
    }
}
