using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Finite B-UI-04 capture of real assigned dialogs and native detached menus with public synthetic ports.</summary>
/// <remarks>Does not replace handlers, bindings or private model state. The parent holds the shared stand lease;
/// every phase has a deadline. Stores are owned here, Views retain their ordinary close/drain contract.
/// No SQL, production selector, cache, document content or successful mutation is used.</remarks>
internal static class CompletedDialogProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect rectangle);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    private static readonly Assembly Views = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll"));
    private static readonly DateTime Audit = new(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);
    private static readonly string LongName = "Синтетическое длинное имя " + string.Join(" ", Enumerable.Repeat("участника визуальной проверки", 5));
    private static readonly string LongPath = "Тестовая папка / " + string.Join(" / ", Enumerable.Repeat("Синтетический длинный раздел", 6));
    private const string Xml = "<Options><Option name='Название' value='Синтетический' /></Options>";
    private static readonly string[] Plan = ["storage-long", "storage-menu", "storage-unavailable", "printed-minimum", "printed-menu", "saveas-long", "saveas-menu", "saveas-validation", "queryname-validation", "employees-hints", "persons-hints", "persons-menu", "singlecatalog-long", "singlecatalog-menu", "rules-long-minimum", "move-minimum", "access-readonly-row", "access-full-row", "document-picker-menu"];
    private static string directory = "", current = "startup";
    private static Window owner = null!;
    private static readonly List<object> captures = [];
    private static int writes;

    [STAThread]
    private static int Main(string[] args)
    {
        directory = args[0];
        bool pickerOnly = args.Length > 1 && args[1] == "picker";
        bool supplemental = args.Length > 1 && args[1] == "supplemental";
        Json("phase-plan.json", pickerOnly ? ["document-picker-menu"] : supplemental ? ["storage-empty", "printed-source", "persons-menu-selected"] : Plan.Where(x => x != "document-picker-menu").ToArray());
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        owner = new Window { Title = "B-UI-04 synthetic owner", Width = 500, Height = 100, Left = 100, Top = 100, Content = new Button { Content = "HOST_SYNTHETIC" } };
        AutomationProperties.SetAutomationId(owner, "BUI04.Owner");
        owner.ContentRendered += async (_, _) =>
        {
            try
            {
                if (pickerOnly) await DocumentPicker();
                else if (supplemental) await Supplemental();
                else
                {
                    await Storage(); await Printed(); await Saved(); await Employees(); await Persons();
                    await SingleCatalog(); await Rules(); await Move(); await Access();
                }
                if (writes != 0) throw new InvalidOperationException("Unexpected mutation port use");
                Json("probe-result.json", new { Success = true, Kind = "HOST_SYNTHETIC", Writes = writes, SqlUsed = false, Phases = captures });
                owner.Close(); application.Shutdown(0);
            }
            catch (Exception error)
            {
                Json("probe-result.json", new { Success = false, Phase = current, FailureType = error.GetType().Name, Writes = writes, SqlUsed = false });
                application.Shutdown(1);
            }
        };
        owner.Show(); return application.Run();
    }

    private static CatalogBrowser Browser(SimulatedCatalogStore store) => new(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
    private static SimulatedCatalogStore Catalog(bool emptyStorage = false) => new([], [new(1, null, LongName)], Enum.GetValues<LookupKind>().ToDictionary(x => x, _ => (IReadOnlyList<LookupEntry>)[new(1, LongName), new(2, "Тестовый получатель")]), new(1, CatalogGrouping.None))
    {
        StorageDirectory = emptyStorage ? [] : Enumerable.Range(1, 105).Select(x => new SimulatedStorageDirectoryEntry(x, null, LongPath + x, x)).ToArray(),
        PrintedForms = Enumerable.Range(1, 105).Select(x => new SimulatedPrintableForm(x, 1, LongName + x)).ToArray(),
        SearchEmployeeDirectory = [new(1, LongName, 0, "Тестовый", "Участник", "", "Test", "Participant"), new(2, "Тестовый получатель", 0, "Тестовый", "Получатель", "", "Test", "Recipient")],
        SearchPersonDirectory = [new(1, LongName, EmployeeSearch.Fold("Тестовый участник")), new(2, "Тестовый получатель", EmployeeSearch.Fold("Тестовый получатель"))], InitialRecentPersons = [1, 2]
    };
    private static SearchEditorOption Option(string name, IReadOnlyDictionary<string, string>? values = null) => new(0, name, values ?? new Dictionary<string, string>(), false);
    private static Window Create(string name, params object?[] values)
    {
        var type = Views.GetType("DocView.Presentation.Wpf." + name, true)!;
        var window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, values, null)!;
        window.Owner = owner; return window;
    }
    private static void Geometry(Window window, double width, double height) { window.SizeToContent = SizeToContent.Manual; window.Width = width; window.Height = height; }
    private static async Task Close(Window window) { if (window.IsVisible) window.Close(); await Until(() => !window.IsVisible); }

    private static async Task Storage()
    {
        using var catalog = Catalog(); var model = new StoragePickerViewModel(Browser(catalog));
        var window = Create("StoragePickerWindow", model, 1); window.Show(); await Until(() => model.Root.Loaded && !model.IsBusy);
        await Phase("storage-long", window); await Phase("storage-menu", window, closeId: "NATIVE_OWNER", menu: Find<TreeView>(window, "Found.StoragePicker.Tree")); await Until(() => !window.IsVisible && !Detached().Any());
        Json("owner-close.json", new { Route = "StoragePicker own HWND WM_CLOSE with native ContextMenu open", Closed = !window.IsVisible, NativePopupsRemaining = Detached().Count() });
        var missing = new StoragePickerViewModel(Browser(catalog)); window = Create("StoragePickerWindow", missing, 999); window.Show();
        await Until(() => missing.Root.Loaded && !missing.IsBusy); await Phase("storage-unavailable", window, closeId: "ESCAPE"); await Until(() => !window.IsVisible);
    }
    private static async Task Printed()
    {
        using var catalog = Catalog(); var model = new PrintedFormPickerViewModel(Browser(catalog)); var window = Create("PrintedFormPickerWindow", model);
        Geometry(window, 256, 279); window.Show(); await Until(() => !model.FormsBusy && model.Forms.Count > 0);
        await Phase("printed-minimum", window); await Phase("printed-menu", window, menu: Find<ListBox>(window, "Found.PrintPicker.Forms")); await Close(window);
    }
    private static async Task Saved()
    {
        var adapter = new LegacySearchXmlAdapter();
        using var saved = new SimulatedSavedQueryStore(Enumerable.Range(1, 105).Select(x => new SavedQuerySnapshot(x, LongName + x, Xml)));
        var port = new SavedReadPort(saved);
        await using var model = new FoundSearchViewModel(new(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter), savedQueries: new(port, adapter, NullLogger<SavedQueryService>.Instance), criteriaEditor: new SearchCriteriaXmlEditor(adapter));
        await model.OpenSavedAsync(1); await model.LoadCriteriaAsync(Xml);
        var window = Create("SearchSaveAsWindow", model); window.Show(); await Until(() => !model.IsBusy && model.SavedItems.Count > 0);
        await Phase("saveas-long", window); await Phase("saveas-menu", window, menu: Find<ListBox>(window, "Found.SaveAs.Names"));
        Find<TextBox>(window, "Found.SaveAs.Name").Text = "";
        await model.SaveQueryAsync("", Xml, saveAs: true);
        await Phase("saveas-validation", window, closeId: "ESCAPE"); await Until(() => !window.IsVisible);
        window = Create("SearchQueryNameWindow", model); window.Show(); Find<TextBox>(window, "Found.QueryName.Text").Text = "";
        await Phase("queryname-validation", window, closeId: "ESCAPE", prepareId: "Found.QueryName.Text", prepareKey: "ENTER"); await Until(() => !window.IsVisible);
    }
    private static async Task Employees()
    {
        using var catalog = Catalog();
        Func<Window, SearchEmployeeChooserRequest, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser = (_, _, _) => Task.FromResult<IReadOnlyList<LookupEntry>?>(null);
        var window = Create("SearchEmployeesWindow", Option("Document.ChangedBy"), Browser(catalog), chooser); window.Show(); window.Activate();
        var input = Find<TextBox>(window, "Found.Employees.TextFirst"); input.Focus(); input.Text = "Тест";
        await Until(() => Detached().Any()); await Phase("employees-hints", window); await Close(window);
    }
    private static async Task Persons()
    {
        using var catalog = Catalog();
        Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser = (_, _, _) => Task.FromResult<IReadOnlyList<LookupEntry>?>(null);
        Func<int, CancellationToken, Task> card = (_, _) => Task.CompletedTask;
        var window = Create("SearchPersonsWindow", Option("ЛицаКонтрагенты"), Browser(catalog), chooser, card); window.Show(); window.Activate();
        var input = Find<TextBox>(window, "Found.Persons.Input"); input.Focus(); input.Text = "Тест";
        await Until(() => Detached().Any()); await Phase("persons-hints", window);
        await Close(window);
        // Escape can route to the real dialog Cancel while dismissing hints. Use a new
        // real editor for the menu case, rather than opening a popup on a closed owner.
        window = Create("SearchPersonsWindow", Option("ЛицаКонтрагенты", new Dictionary<string, string> { ["value"] = "1,2" }), Browser(catalog), chooser, card);
        window.Show();
        await Phase("persons-menu", window, menu: Find<ListBox>(window, "Found.Persons.Items")); await Close(window);
    }
    private static async Task SingleCatalog()
    {
        using var catalog = Catalog(); var model = new LookupViewModel(Browser(catalog), LookupKind.Accounting, "", multiple: false);
        var window = Create("SearchSingleCatalogWindow", model); window.Show(); await Until(() => !model.IsBusy && model.Items.Count > 0);
        await Phase("singlecatalog-long", window); await Phase("singlecatalog-menu", window, menu: Find<ListBox>(window, "Found.SingleCatalog.Items")); await Close(window);
    }
    private static async Task Rules()
    {
        var archive = new SimulatedArchiveReader(); using var catalog = Catalog();
        await using var model = new FolderRulesViewModel(new(1, 11), LongPath, new(archive, archive, archive, NullLogger<FolderRuleService>.Instance), new(archive, NullLogger<ArchiveBrowser>.Instance));
        Func<LookupKind, string, LookupViewModel> lookups = (kind, text) => new(Browser(catalog), kind, text);
        Func<Window, string, CancellationToken, Task<DocumentDetails?>> documents = (_, _, _) => Task.FromResult<DocumentDetails?>(null);
        var window = Create("FolderRulesWindow", model, lookups, documents); Geometry(window, 423, 300); window.Show(); await Until(() => !model.IsBusy);
        await Phase("rules-long-minimum", window, closeId: "FolderRules.Close"); await Until(() => !window.IsVisible);
    }
    private static async Task Move()
    {
        var archive = new SimulatedArchiveReader(); var source = new FolderNode(new(1, 10), "Синтетическая перемещаемая папка", [], true);
        var root = new FolderNode(new(1), "Синтетическое дерево", [source, new(new(1, 11), LongPath, [], true)], true);
        var model = new FolderMoveViewModel(source, [root], new(archive, NullLogger<FolderMover>.Instance));
        var window = Create("FolderMoveWindow", model); Geometry(window, 460, 340); window.Show();
        await Phase("move-minimum", window, closeId: "ESCAPE"); await Until(() => !window.IsVisible);
    }
    private static async Task Access()
    {
        var archive = new SimulatedArchiveReader(); using var catalog = Catalog(); var port = new GrantReadPort();
        await using var model = new SharedFolderCommandsViewModel(new(new SimulatedSharedFolderStore(archive), port, NullLogger<SharedFolderService>.Instance), new(1, 11));
        Func<string, LookupViewModel> lookup = text => new(Browser(catalog), LookupKind.Employee, text);
        var window = Create("SharedFolderAccessWindow", model, LongPath, lookup); Geometry(window, 330, 330); window.Show(); await Until(() => !model.IsBusy && model.Grants.Count == 2);
        var list = Find<DataGrid>(window, "SharedAccess.List"); list.SelectedIndex = 0; await Phase("access-readonly-row", window);
        list.SelectedIndex = 1; await Phase("access-full-row", window, closeId: "SharedAccess.Close"); await Until(() => !window.IsVisible);
    }
    private static async Task DocumentPicker()
    {
        using var catalog = Catalog();
        var results = new SearchResultsBrowser(new SimulatedSearchResultsReader(new([]), new Dictionary<int, ISavedQueryStore>(), []), NullLogger<SearchResultsBrowser>.Instance);
        var adapter = new LegacySearchXmlAdapter(); var analyzed = new SearchXmlAnalyzer(adapter).Analyze(Xml, Audit);
        var model = new SearchDocumentPickerViewModel(results, 1, new FoundCriteriaSearch(analyzed.Criteria, FoundSearchMode.Replace));
        var surface = new SearchDocumentPickerSurface(Browser(catalog), results);
        var window = Create("SearchDocumentPickerWindow", model, surface, "Синтетический запрос", null, null, null); window.Show(); await Until(() => model.Loaded && !model.IsBusy);
        await Phase("document-picker-menu", window, menu: Find<DataGrid>(window, "Found.DocumentPicker.Documents")); await Close(window);
    }

    /// <summary>Additional affected states; keeps the prior completed whole matrix out of this focused run.</summary>
    private static async Task Supplemental()
    {
        using var catalog = Catalog(emptyStorage: true);
        var storage = new StoragePickerViewModel(Browser(catalog));
        var window = Create("StoragePickerWindow", storage, null);
        window.Show(); await Until(() => storage.Root.Loaded && !storage.IsBusy);
        await Phase("storage-empty", window, closeId: "ESCAPE"); await Until(() => !window.IsVisible);
        var printed = new PrintedFormPickerViewModel(Browser(catalog));
        window = Create("PrintedFormPickerWindow", printed); window.Show();
        await Until(() => !printed.FormsBusy && printed.Forms.Count > 0);
        await Phase("printed-source", window, closeId: "ESCAPE"); await Until(() => !window.IsVisible);
        Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser = (_, _, _) => Task.FromResult<IReadOnlyList<LookupEntry>?>(null);
        Func<int, CancellationToken, Task> card = (_, _) => Task.CompletedTask;
        window = Create("SearchPersonsWindow", Option("ЛицаКонтрагенты", new Dictionary<string, string> { ["value"] = "1,2" }), Browser(catalog), chooser, card);
        window.Show(); var people = Find<ListBox>(window, "Found.Persons.Items"); people.SelectedIndex = 0;
        await Phase("persons-menu-selected", window, menu: people); await Close(window);
    }

    private static async Task Phase(string name, Window window, string closeId = "", Control? menu = null, string prepareId = "", string prepareKey = "")
    {
        current = name; window.Activate(); await window.Dispatcher.InvokeAsync(window.UpdateLayout); await Task.Delay(100);
        if (menu is TreeView tree) All<TreeViewItem>(tree).First(x => x.IsVisible).Focus();
        else menu?.Focus();
        var handle = new WindowInteropHelper(window).Handle;
        string[] tabIds = name == "saveas-long" ? ["Found.SaveAs.Save", "Found.SaveAs.Cancel", "Found.SaveAs.Save", "Found.SaveAs.Name"] : [];
        Json(name + ".prepare.json", new { WindowHandle = handle.ToInt64(), MenuId = menu is null ? "" : AutomationProperties.GetAutomationId(menu), PrepareId = prepareId, PrepareKey = prepareKey, TabIds = tabIds });
        File.WriteAllText(Path.Combine(directory, name + ".prepare"), "ready");
        for (int index = 0; index < tabIds.Length; index++)
        {
            await Until(() => File.Exists(Path.Combine(directory, name + ".focus" + index)), 60);
            if (Keyboard.FocusedElement is not DependencyObject focused || AutomationProperties.GetAutomationId(focused) != tabIds[index]) throw new InvalidOperationException("Native Tab focus route changed");
            File.WriteAllText(Path.Combine(directory, name + ".focus-ack" + index), "actual focus asserted");
        }
        await Until(() => File.Exists(Path.Combine(directory, name + ".prepared")), 60);
        await Task.Delay(150); await window.Dispatcher.InvokeAsync(window.UpdateLayout);
        var popups = Detached().ToArray(); if (menu is not null && (popups.Length != 1 || menu.ContextMenu?.IsOpen != true)) throw new InvalidOperationException("Expected native menu did not open");
        GetClientRect(handle, out var client);
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(handle, 2), ref monitor)) throw new InvalidOperationException("Native monitor measurement failed");
        var controls = All<FrameworkElement>(window).Where(x => x.IsVisible && AutomationProperties.GetAutomationId(x).Length > 0).Select(x =>
        {
            var bounds = x.TransformToAncestor(window).TransformBounds(new Rect(new Size(x.ActualWidth, x.ActualHeight)));
            return new { Id = AutomationProperties.GetAutomationId(x), x.IsEnabled, bounds.X, bounds.Y, bounds.Width, bounds.Height };
        }).ToArray();
        var popupStates = popups.Select(source =>
        {
            GetClientRect(source.Handle, out var area); GetWindowRect(source.Handle, out var rect);
            var fonts = All<Control>(source.RootVisual).Where(x => x is ListBox or ContextMenu).Select(x => new { Kind = x.GetType().Name, FontFamily = x.FontFamily.Source, x.FontSize }).ToArray();
            var menuItems = All<MenuItem>(source.RootVisual).Where(x => x.IsVisible).Select(x => new { x.Header, x.IsEnabled }).ToArray();
            bool fits = rect.Left >= monitor.Work.Left && rect.Top >= monitor.Work.Top && rect.Right <= monitor.Work.Right && rect.Bottom <= monitor.Work.Bottom;
            if (!fits) throw new InvalidOperationException("Native popup exceeds measured monitor working area");
            return new { WindowHandle = source.Handle.ToInt64(), ClientWidth = area.Right - area.Left, ClientHeight = area.Bottom - area.Top, Dpi = GetDpiForWindow(source.Handle), rect.Left, rect.Top, Width = rect.Right - rect.Left, Height = rect.Bottom - rect.Top, Fonts = fonts, Items = menuItems, FitsNativeWorkArea = fits };
        }).ToArray();
        var state = new { Phase = name, Kind = "HOST_SYNTHETIC", WindowHandle = handle.ToInt64(), Dpi = GetDpiForWindow(handle), ClientWidth = client.Right - client.Left, ClientHeight = client.Bottom - client.Top, FontFamily = window.FontFamily.Source, window.FontSize, WorkArea = new { monitor.Work.Left, monitor.Work.Top, monitor.Work.Right, monitor.Work.Bottom }, PopupHandles = popups.Select(x => x.Handle.ToInt64()).ToArray(), PopupStates = popupStates, DismissPopup = popups.Length > 0 && closeId != "NATIVE_OWNER", CloseId = closeId, Controls = controls, NativeTabOrder = tabIds };
        captures.Add(state); Json(name + ".json", state); File.WriteAllText(Path.Combine(directory, name + ".ready"), "ready");
        await Until(() => File.Exists(Path.Combine(directory, name + ".release")), 60);
    }
    private static IEnumerable<HwndSource> Detached() => PresentationSource.CurrentSources.OfType<HwndSource>().Where(x => !x.IsDisposed && x.RootVisual is UIElement { IsVisible: true } root && (All<ContextMenu>(root).Any(x => x.IsOpen) || All<ListBox>(root).Any(x => AutomationProperties.GetAutomationId(x).StartsWith("Found.", StringComparison.Ordinal) && AutomationProperties.GetAutomationId(x).Contains("Hints", StringComparison.Ordinal) && x.IsVisible && x.Items.Count > 0)));
    private static T Find<T>(DependencyObject root, string id) where T : FrameworkElement => All<T>(root).Single(x => AutomationProperties.GetAutomationId(x) == id);
    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    { if (root is T value) yield return value; for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) foreach (var item in All<T>(VisualTreeHelper.GetChild(root, index))) yield return item; }
    private static async Task Until(Func<bool> predicate, int seconds = 15)
    { var timer = Stopwatch.StartNew(); while (!predicate()) { if (timer.Elapsed.TotalSeconds > seconds) throw new TimeoutException(); await Task.Delay(25); } }
    private static void Json(string path, object value) => File.WriteAllText(Path.Combine(directory, path), JsonSerializer.Serialize(value));
    private sealed class SavedReadPort(SimulatedSavedQueryStore store) : ISavedQueryStore
    {
        public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) => store.ListAsync(page, token);
        public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token) => store.ReadAsync(id, token);
        public Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token) { writes++; throw new InvalidOperationException("Capture disallows writes"); }
        public Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token) { writes++; throw new InvalidOperationException("Capture disallows writes"); }
    }
    private sealed class GrantReadPort : ISharedGrantStore
    {
        public Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<SharedFolderGrant>?>([new(1, folder, 2, LongName, SharedFolderAccess.ReadOnly, 1, Audit), new(2, folder, 3, LongName + " 2", SharedFolderAccess.FullAccess, 1, Audit)]); }
        public Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token) { writes++; throw new InvalidOperationException("Capture disallows writes"); }
    }
}
