using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private static readonly List<string> checks = [];
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 2) return 2;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])); exit = 0; }
            catch (Exception error) { failure = error.GetType().Name; }
            finally
            {
                var receipt = new
                {
                    Scope = "ACTUAL_NATIVE_SAVE_WINDOW_SYNTHETIC_PORTS_NO_NATIVE_SQL_OR_SAVE",
                    Checks = checks, FailureType = failure, Success = exit == 0,
                    WpfAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(FaxWindow).Assembly.Location))),
                    RemainingOwnWindows = app.Windows.Count
                };
                File.WriteAllText(Path.Combine(args[0], "save-directories.json"), JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }

    private static async Task RunAsync(string evidence, string worker)
    {
        Directory.CreateDirectory(evidence); string nonce = Guid.NewGuid().ToString("N"); string temp = Path.GetTempPath();
        using var store = new SimulatedCatalogStore([], Enumerable.Range(1, 1500).Select(id => new SimulatedCatalogType(id, null, $"Type {id:D4}")).ToArray(),
            new Dictionary<LookupKind, IReadOnlyList<LookupEntry>> { [LookupKind.Person] = Enumerable.Range(1, 1500).Select(id => new LookupEntry(id, $"Person {id:D4}")).ToArray() }, new(1))
        {
            SearchPersonDirectory = Enumerable.Range(1, 1500).Select(id => new SimulatedPersonDirectoryEntry(id, $"Person {id:D4}", $"Person {id:D4}")).ToArray(),
            StorageDirectory = Enumerable.Range(1, 1500).Select(id => new SimulatedStorageDirectoryEntry(id, null, $"Storage {id:D4}", id)).ToArray()
        };
        var directories = new PagedSaveDirectoryViewModel(new(store, store, store, store, NullLogger<CatalogBrowser>.Instance));
        var options = new StandDocumentSaveRuntimeOptions(worker, Path.Combine(temp, "docview-editing-" + nonce),
            Path.Combine(temp, "docview-save-archive-" + nonce), 1, 1, new(true, [new(1499, true, false, [])], [1498, 1499], [1]),
            Path.Combine(temp, "docview-save-simulator-" + nonce), Path.Combine(temp, "docview-save-journal-" + nonce), Path.Combine(temp, "docview-save-artifacts-" + nonce));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, deadline.Token);
        // Borrowed fixture ports are used only for detached defaults/UI. No Save/Review or native SQL is invoked.
        var model = new DocumentSaveViewModel(runtime.CreationReview, runtime.Saves, new NoEffects(), 1, 1, new WorkDocumentContext(new(1, null)),
            DocumentSaveBackend.NativeArchive, new(new(1499, "", "", null, false, ""), false, true, [1498]),
            new(runtime.CreationTypes), NullLogger<DocumentSaveViewModel>.Instance);
        var type = typeof(FaxWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentSaveWindow", throwOnError: true)!;
        var window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
            [model, NullLoggerFactory.Instance, Array.Empty<LookupEntry>(), Array.Empty<LookupEntry>(), Array.Empty<LookupEntry>(), true, directories], null)!;
        try
        {
            var shown = (Task)type.GetMethod("ShowAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
            await WaitAsync(() => model.CanEdit && Find<ComboBox>(window, "Save.New.Type").SelectedItem is LookupEntry { Id: 1499, Caption: "Type 1499" });
            Check(new WindowInteropHelper(window).Handle != IntPtr.Zero, "NativeSaveHwndOpened");
            Check(Find<ListBox>(window, "Save.New.Persons").Items.Cast<LookupEntry>().Single().Id == 1498, "SelectedPersonAfter1024Displayed");
            await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), System.Windows.Threading.DispatcherPriority.Render);
            Capture(window, Path.Combine(evidence, "save-selected.png"));
            Click(window, "Save.New.ChooseType"); var chooser = await OwnedWindowAsync("Lookup.TypePicker.Window");
            Find<TextBox>(chooser, "Lookup.TypePicker.Filter").Text = "1499";
            await WaitAsync(() => Find<ListBox>(chooser, "Lookup.TypePicker.Types").Items.Cast<LookupEntry>().Any(row => row.Id == 1499));
            Find<ListBox>(chooser, "Lookup.TypePicker.Types").SelectedItem = Find<ListBox>(chooser, "Lookup.TypePicker.Types").Items.Cast<LookupEntry>().Single(row => row.Id == 1499);
            await WaitAsync(() => Find<Button>(chooser, "Lookup.TypePicker.Apply").IsEnabled); Click(chooser, "Lookup.TypePicker.Apply");
            await WaitAsync(() => !chooser.IsVisible && window.IsEnabled); Check(model.Input.Values.TypeId == 1499, "TypeBeyond1024ChosenThroughOwnedWindow");

            Click(window, "Save.New.ChoosePersons"); chooser = await OwnedWindowAsync("Lookup.Window");
            await WaitAsync(() => Find<DataGrid>(chooser, "Lookup.Available").Items.Count == 100);
            Find<TextBox>(chooser, "Lookup.Text").Text = "1499"; Click(chooser, "Lookup.Search");
            await WaitAsync(() => Find<DataGrid>(chooser, "Lookup.Available").Items.Cast<LookupEntry>().Any(row => row.Id == 1499));
            var available = Find<DataGrid>(chooser, "Lookup.Available"); available.SelectedItem = available.Items.Cast<LookupEntry>().Single(row => row.Id == 1499);
            Click(chooser, "Lookup.Choose"); Click(chooser, "Lookup.Apply"); await WaitAsync(() => !chooser.IsVisible && window.IsEnabled);
            Check(model.Input.EditablePersonIds.SequenceEqual([1498, 1499]), "PersonBeyond1024AppliedWithoutDroppingOriginalId");

            var before = model.Input;
            Click(window, "Save.New.ChoosePersons"); chooser = await OwnedWindowAsync("Lookup.Window");
            Click(chooser, "Lookup.Clear"); Click(chooser, "Lookup.Cancel"); await WaitAsync(() => !chooser.IsVisible && window.IsEnabled);
            Check(model.Input == before, "CancelledPickerLeavesDraftUntouched");

            Click(window, "Save.New.ChooseStorage"); chooser = await OwnedWindowAsync("Found.StoragePicker.Window");
            var storage = (StoragePickerViewModel)chooser.GetType().GetField("controller", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(chooser)!;
            await WaitAsync(() => !storage.IsBusy && storage.Root.Loaded);
            await storage.InitializeAsync(1499); await WaitAsync(() => Find<Button>(chooser, "Found.StoragePicker.OK").IsEnabled);
            Check(new WindowInteropHelper(chooser).Handle != IntPtr.Zero && storage.Root.Offset == 1400, "ActualStorageWindowShowsBoundedSelectedRoute");
            Click(chooser, "Found.StoragePicker.OK"); await WaitAsync(() => !chooser.IsVisible && window.IsEnabled);
            Check(model.OriginalStorageId == 1499, "StorageBeyond1024Applied");

            Click(window, "Save.New.ChoosePersons"); chooser = await OwnedWindowAsync("Lookup.Window");
            await CloseAsync(window); await shown;
            Check(!chooser.IsVisible && !window.IsVisible && System.Windows.Application.Current.Windows.Count == 0, "ParentCloseDrainsOwnedLookupHwnd");
        }
        finally { await CloseAsync(window); await model.DisposeAsync(); }
    }

    private static Task CloseAsync(Window window) => (Task)window.GetType().GetMethod("CloseOwnedAsync", BindingFlags.Public | BindingFlags.Instance)!.Invoke(window, null)!;
    private static async Task<Window> OwnedWindowAsync(string id)
    {
        await WaitAsync(() => System.Windows.Application.Current.Windows.Cast<Window>().Any(window => AutomationProperties.GetAutomationId(window) == id && window.IsVisible));
        return System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == id && window.IsVisible);
    }
    private static async Task WaitAsync(Func<bool> predicate)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!predicate()) { if (DateTime.UtcNow >= deadline) throw new TimeoutException("Owned GUI assertion deadline"); await Task.Delay(40); }
    }
    private static T Find<T>(Window window, string id) where T : FrameworkElement =>
        Walk(window).OfType<T>().Single(element => AutomationProperties.GetAutomationId(element) == id);
    private static void Click(Window window, string id)
    {
        var button = Find<Button>(window, id); if (!button.IsEnabled) throw new InvalidOperationException("Owned button disabled: " + id);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>(); var queue = new Queue<DependencyObject>(); queue.Enqueue(root);
        while (queue.TryDequeue(out var next))
        {
            if (!seen.Add(next)) continue; yield return next;
            foreach (var child in LogicalTreeHelper.GetChildren(next).OfType<DependencyObject>()) queue.Enqueue(child);
            if (next is Visual) for (int index = 0; index < VisualTreeHelper.GetChildrenCount(next); index++) queue.Enqueue(VisualTreeHelper.GetChild(next, index));
        }
    }
    private static void Check(bool value, string label) { if (!value) throw new InvalidOperationException(label); checks.Add(label); }
    private static void Capture(Window window, string file)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var output = File.Create(file); encoder.Save(output);
    }
    private sealed class NoEffects : IDocumentSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new InvalidOperationException("No file effects in GUI proof");
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => throw new InvalidOperationException("No Save/Review in GUI proof");
    }
}
