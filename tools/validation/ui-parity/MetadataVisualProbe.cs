using System.Collections.Immutable;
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
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using RectD = System.Windows.Rect;

/// <summary>One B-UI-02 synthetic fixture for real transferred Views and existing public ports.</summary>
/// <remarks>No SQL, production configuration, private model state or replacement bindings/handlers.
/// Only test-window geometry and public UI input are preset for matched comparisons. The parent owns
/// a finite supervisor; each phase has a deadline and every borrowed model is drained before exit.</remarks>
internal static class MetadataVisualProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr handle, out Rect rect);
    private static readonly Assembly Views = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll"));
    private static string directory = "";
    private static Window owner = null!;
    private static Button anchor = null!;
    private static readonly List<object> measured = [];
    private static string currentPhase = "startup", failedInvariant = "";
    private static string only = "all";
    private static int propertyWrites;
    private static readonly DocumentReadContext Scope = new DocumentNodeContext(1);
    private static readonly DateTime Audit = new(2026, 10, 3, 12, 0, 0, DateTimeKind.Utc);
    private const string LongCaption = "Синтетический документ с длинным названием для проверки расположения реквизитов";
    internal static readonly string[] Phases = ["properties-read", "properties-edit-minimum", "properties-validation", "properties-busy", "rights-minimum", "rights-next", "property-number-warning", "property-country-warning", "link-role-long", "links-long", "similar-minimum", "similar-selected", "rule-minimum", "types-empty", "types-no-search-flags", "employees-inline-hints", "date-equal", "date-range", "numeric-equal", "decision-delete-rule", "decision-remove-grant", "decision-remove-membership", "decision-zero-results", "decision-unsupported-query", "catalog-share-long", "source-search-find-id"];

    [STAThread]
    private static int Main(string[] args)
    {
        directory = args[0]; only = Environment.GetEnvironmentVariable("DOCVIEW_B_UI02_ONLY") ?? "all";
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        string[] plan = only switch { "corrections" => ["links-long", "types-empty", "types-no-search-flags", "employees-inline-hints"], "links" => ["links-long"], "types" => ["types-empty", "types-no-search-flags"], "employees" => ["employees-inline-hints"], _ => Phases };
        Json("phase-plan.json", plan);
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        anchor = new Button { Content = "HOST_SYNTHETIC", Width = 160, Height = 24 };
        owner = new Window { Title = "B metadata synthetic fixture", Content = anchor, Width = 500, Height = 100, Left = 100, Top = 100 };
        owner.ContentRendered += async (_, _) =>
        {
            try
            {
                if (only == "corrections") { await Links(); await Types(); await Employees(); }
                else if (only == "links") await Links();
                else if (only == "types") await Types();
                else if (only == "employees") await Employees();
                else
                {
                await Properties(); await Rights();
                await Prompt("property-number-warning", "DocumentPropertyDecisionWindow", "AskAsync", "Properties.Confirm.NoNumber", DocumentPropertyIssue.MissingNumber);
                await Prompt("property-country-warning", "DocumentPropertyDecisionWindow", "AskAsync", "Properties.Confirm.Cancel", DocumentPropertyIssue.CountryMismatch);
                await Role(); await Links(); await Similar(); await Rule(); await Types(); await Employees(); await Intervals(); await Decisions(); await Share(); await SourceSearch();
                }
                Json("probe-result.json", new { Success = true, Kind = "HOST_SYNTHETIC", Phases = measured, PropertyWrites = propertyWrites, SqlUsed = false });
                owner.Close(); application.Shutdown(0);
            }
            catch (Exception error)
            {
                Json("probe-result.json", new { Success = false, Kind = "HOST_SYNTHETIC", ExceptionType = error.GetType().Name, Phase = currentPhase, Invariant = failedInvariant, Phases = measured });
                application.Shutdown(1);
            }
        };
        owner.Show(); return application.Run();
    }

    private static async Task Properties()
    {
        var port = new PropertyPorts(); var archive = new SimulatedArchiveReader();
        await using var history = new WorkHistoryViewModel(new WorkHistory(new WorkBatchService(archive, NullLogger<WorkBatchService>.Instance)));
        var service = new DocumentPropertyService(port, NullLogger<DocumentPropertyService>.Instance);
        var model = new DocumentPropertiesViewModel(service, port, Scope, 1, NullLogger<DocumentPropertiesViewModel>.Instance, history,
            new(port, NullLogger<SimilarDocumentService>.Instance), port, new(port, NullLogger<DocumentPropertyPersonsService>.Instance), port);
        var type = Views.GetType("DocView.Presentation.Wpf.DocumentPropertiesWindow", true)!;
        var logger = typeof(NullLogger<>).MakeGenericType(type).GetField("Instance")!.GetValue(null)!;
        var window = Create("DocumentPropertiesWindow", model, logger); Geometry(window, 620, 470); window.Show();
        await Until(() => model.State == DocumentPropertyEditorState.Viewing && model.CreatorCaption.Length > 0);
        await Phase("properties-read", window);
        Require(model.State == DocumentPropertyEditorState.Editing && model.CanEditDescription, "Actual edit command");
        await Phase("properties-edit-minimum", window);
        var date = Find<DatePicker>(window, "Properties.Date"); date.Focus(); date.Text = "не дата";
        Find<Button>(window, "Properties.Close").Focus();
        await Until(() => model.DateInputError);
        Require(!model.SaveCommand.CanExecute(null), "Invalid date keeps Save disabled");
        await Phase("properties-validation", window);
        port.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var loading = model.LoadCommand.ExecuteAsync(); await Until(() => model.IsBusy);
        Require(!Find<TextBox>(window, "Properties.Name").IsEnabled, "Real reload disables input");
        await Phase("properties-busy", window); port.Hold.TrySetResult(); await loading;
        window.Close(); await Until(() => !window.IsVisible); await model.DisposeAsync();
        propertyWrites += port.Writes; Require(port.Writes == 0, "Property host never writes");
    }
    private static async Task Rights()
    {
        var model = new DocumentRightsViewModel(new(new RightsPort(), NullLogger<DocumentRightsService>.Instance), Scope, 1, NullLogger<DocumentRightsViewModel>.Instance);
        var window = Create("DocumentRightsWindow", model); Geometry(window, 320, 260); window.Show();
        await Until(() => model.Page is not null && !model.LoadCommand.IsRunning); await Phase("rights-minimum", window);
        await Until(() => model.Offset == 100 && !model.LoadCommand.IsRunning); await Phase("rights-next", window, "Properties.Rights.Close");
        await Until(() => !window.IsVisible); await model.DisposeAsync();
    }
    private static async Task Prompt(string phase, string view, string method, string closeId, params object?[] arguments)
    {
        var window = Create(view, arguments); var completion = (Task)window.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        await Until(() => window.IsVisible); await Phase(phase, window, closeId);
        await completion.WaitAsync(TimeSpan.FromSeconds(10));
        measured.Add(new { Phase = phase, Returned = completion.GetType().GetProperty("Result")?.GetValue(completion)?.ToString() });
    }
    private static async Task Role()
    {
        var root = Snapshot(); var target = root with { DocumentId = 2, PersistedDate = Audit.AddDays(1), Values = root.Values with { Date = new DateOnly(2026, 10, 4) } };
        var window = Create("DocumentLinkRoleWindow", root, target); Geometry(window, 500, 480);
        var completion = (Task<CatalogLinkDirection?>)window.GetType().GetMethod("PickAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        Require(Find<Button>(window, "Links.Role.Results").IsEnabled && !Find<Button>(window, "Links.Role.Bases").IsEnabled, "Existing source date direction gate");
        await Phase("link-role-long", window, "Links.Role.Results");
        Require(await completion.WaitAsync(TimeSpan.FromSeconds(10)) == CatalogLinkDirection.Results, "Original role decision");
    }
    private static async Task Links()
    {
        using var catalog = Catalog(); var browser = Browser(catalog);
        var model = new DocumentLinkPopupViewModel(browser, new CatalogDocumentContext(CatalogPath.Root, new(1, CatalogGrouping.None)), 1001);
        var window = Create("DocumentLinksWindow", model, anchor, null, null, null, false);
        var completion = (Task<bool>)window.GetType().GetMethod("PickAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        await Until(() => model.Initialized && !model.IsBusy);
        await Phase("links-long", window, "ESCAPE"); Require(!await completion.WaitAsync(TimeSpan.FromSeconds(10)), "Escape never requests catalog insertion");
        await model.DisposeAsync();
    }
    private static async Task Similar()
    {
        var port = new PropertyPorts(); var original = Snapshot(); var draft = new DocumentPropertyDraft(original.Values, true, false, [11]);
        var facts = new DocumentPropertyFacts(1, true, false, true);
        var review = new DocumentPropertyReview(Scope, original, draft, facts, DocumentPropertyRules.Review(original, draft, facts, new(2026, 10, 6)));
        await using var model = new SimilarDocumentsViewModel(new(port, NullLogger<SimilarDocumentService>.Instance), review, NullLogger.Instance, default);
        await model.LoadCommand.ExecuteAsync(); var window = Create("SimilarDocumentsWindow", model); Geometry(window, 620, 340);
        var completion = (Task<SimilarDocumentDecision>)window.GetType().GetMethod("PickAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        await Phase("similar-minimum", window);
        Find<DataGrid>(window, "Properties.Similar.Documents").SelectedIndex = 0;
        Require(model.SelectedDocumentId == 2 && model.Accepts(new(SimilarDocumentChoice.Merge, 2)), "Real grid selection permits frozen decision");
        await Phase("similar-selected", window, "Properties.Similar.Merge"); var result = await completion.WaitAsync(TimeSpan.FromSeconds(10));
        Require(result == new SimilarDocumentDecision(SimilarDocumentChoice.Merge, 2), "Original separate merge handoff only");
    }
    private static async Task Rule()
    {
        var archive = new SimulatedArchiveReader(); using var catalog = Catalog();
        await using var model = new FolderRulesViewModel(new(1, 11), "Синтетическая папка", new(archive, archive, archive, NullLogger<FolderRuleService>.Instance), new(archive, NullLogger<ArchiveBrowser>.Instance));
        var draft = model.BeginEdit(); draft.Name = LongCaption;
        Func<LookupKind, string, LookupViewModel> lookup = (kind, value) => new(Browser(catalog), kind, value);
        Func<Window, string, CancellationToken, Task<DocumentDetails?>> documents = (_, _, _) => Task.FromResult<DocumentDetails?>(null);
        var window = Create("FolderRuleEditorWindow", model, draft, lookup, documents); Geometry(window, 630, 460); window.Show();
        await Phase("rule-minimum", window, "FolderRule.Cancel"); await Until(() => !window.IsVisible);
    }
    private static async Task Types()
    {
        using var catalog = Catalog();
        foreach (bool flags in new[] { true, false })
        {
            var model = new DocumentTypePickerViewModel(Browser(catalog)); var window = Create("DocumentTypePickerWindow", model, flags); window.Show();
            await Until(() => !model.IsBusy && model.Items.Count > 0);
            if (flags) { Find<TextBox>(window, "Lookup.TypePicker.Filter").Text = "NO_SYNTHETIC_MATCH"; await Until(() => !model.IsBusy && model.Items.Count == 0); }
            else Require(Find<CheckBox>(window, "Lookup.Descendants").Visibility == Visibility.Collapsed, "Original no-search-flags state");
            await Phase(flags ? "types-empty" : "types-no-search-flags", window, "Lookup.TypePicker.Cancel"); await Until(() => !window.IsVisible); await model.DisposeAsync();
        }
    }
    private static async Task Employees()
    {
        using var catalog = Catalog(); Func<Window, SearchEmployeeChooserRequest, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> chooser = (_, _, _) => Task.FromResult<IReadOnlyList<LookupEntry>?>(null);
        var window = Create("SearchEmployeesWindow", Option("Document.ChangedBy"), Browser(catalog), chooser); window.Show();
        await Task.Yield(); window.Activate(); var input = Find<TextBox>(window, "Found.Employees.TextFirst"); input.Focus(); input.Text = "Тест";
        await Until(() => PopupSources().Any());
        await Phase("employees-inline-hints", window, "Found.Employees.Cancel"); await Until(() => !window.IsVisible);
    }
    private static async Task Intervals()
    {
        foreach (var (phase, name, min, max) in new[] { ("date-equal", "Дата", "03.10.2026", "03.10.2026"), ("date-range", "Дата", "01.10.2026", "03.10.2026"), ("numeric-equal", "СуммаДокумента", "12.5", "12.5") })
            await Prompt(phase, "SearchIntervalWindow", "EditAsync", "Found.Interval.Cancel", Option(name, new Dictionary<string, string> { ["min"] = min, ["max"] = max }), Audit);
    }
    private static async Task Decisions()
    {
        foreach (var (phase, text, details) in new[] {
            ("decision-delete-rule", "Удалить выбранные правила (1)? Документы останутся в папках.", ""),
            ("decision-remove-grant", "Удалить выбранный общий доступ? Документы и расположения сохранятся.", ""),
            ("decision-remove-membership", "Удалить выбранные расположения общей папки? Архив и другие папки сохранятся.", ""),
            ("decision-zero-results", "Документы не найдены. Изменить запрос и повторить поиск?", "") })
            await Prompt(phase, "SearchDecisionWindow", "AskAsync", "Found.Decision.No", text, details);
        await using var review = new FoundSearchViewModel(new(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(new LegacySearchXmlAdapter()));
        await review.ReviewXmlForSelectionAsync("<Options><Option name='SyntheticUnsupported' value='synthetic' /></Options>");
        Require(review.CanConfirmXml && review.XmlReview.Length > 0, "Actual unsupported-query review state");
        await Prompt("decision-unsupported-query", "SearchDecisionWindow", "AskAsync", "Found.Decision.No", review.Status, review.XmlReview);
    }
    private static async Task Share()
    {
        using var catalog = Catalog(); await using var model = new CatalogViewModel(Browser(catalog)); await model.InitializeSessionAsync();
        var window = Create("CatalogShareWindow", model, LongCaption, 2); window.Show();
        await Phase("catalog-share-long", window, "Catalog.Share.Cancel"); await Until(() => !window.IsVisible);
    }
    private static async Task SourceSearch()
    {
        var store = new SimulatedFoundSearchStore([]); var adapter = new LegacySearchXmlAdapter();
        var model = new FoundSearchViewModel(new(store, NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter), criteriaEditor: new SearchCriteriaXmlEditor(adapter));
        Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit = (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
        Func<Window, FoundSearchViewModel, Task<bool>> save = (_, _) => Task.FromResult(false);
        var window = Create("SourceSearchWindow", model, "<Options><Option name='Название' value='Синтетический' /></Options>", edit, save, true, false); window.Show();
        await Until(() => model.CriteriaDocument is not null && !model.IsBusy);
        await Phase("source-search-find-id", window, "Found.Close"); await Until(() => !window.IsVisible); await model.DisposeAsync();
    }

    private static Window Create(string name, params object?[] args)
    {
        var type = Views.GetType("DocView.Presentation.Wpf." + name, true)!;
        var window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, args, null)!;
        window.Owner = owner;
        if (name == "DocumentPropertyDecisionWindow") Geometry(window, 430, 220);
        if (name == "SearchDecisionWindow") Geometry(window, (string)args[1]! == "" ? 430 : 520, (string)args[1]! == "" ? 190 : 300);
        if (name == "CatalogShareWindow") Geometry(window, 430, 220);
        return window;
    }
    private static void Geometry(Window window, double width, double height) { window.SizeToContent = SizeToContent.Manual; window.Width = width; window.Height = height; }
    private static async Task Phase(string id, Window window, string closeId = "")
    {
        currentPhase = id; await window.Dispatcher.InvokeAsync(window.UpdateLayout); await Task.Delay(100);
        var handle = new WindowInteropHelper(window).Handle; Require(handle != 0 && window.IsVisible, "Real visible phase window");
        GetClientRect(handle, out var client);
        var controls = All<FrameworkElement>(window).Where(x => x.IsVisible && AutomationProperties.GetAutomationId(x).Length > 0).Select(x =>
        { var bounds = x.TransformToAncestor(window).TransformBounds(new RectD(new Size(x.ActualWidth, x.ActualHeight))); return new { Id = AutomationProperties.GetAutomationId(x), x.IsEnabled, bounds.X, bounds.Y, bounds.Width, bounds.Height }; }).ToArray();
        var chooserEdges = All<Button>(window).Where(x => x.IsVisible && AutomationProperties.GetAutomationId(x).StartsWith("FolderRule.Choose.", StringComparison.Ordinal)).Select(x =>
        {
            var presenter = Ancestors(x).OfType<ScrollContentPresenter>().First();
            var bounds = x.TransformToAncestor(presenter).TransformBounds(new RectD(new Size(x.ActualWidth, x.ActualHeight)));
            var scroll = Ancestors(x).OfType<ScrollViewer>().First();
            var bar = All<ScrollBar>(scroll).Single(v => v.IsVisible && v.Orientation == Orientation.Vertical);
            var buttonRight = x.TransformToAncestor(scroll).TransformBounds(new RectD(new Size(x.ActualWidth, x.ActualHeight))).Right;
            var scrollbarLeft = bar.TransformToAncestor(scroll).Transform(new Point()).X;
            return new { Id = AutomationProperties.GetAutomationId(x), Right = bounds.Right, ViewportWidth = presenter.ActualWidth, ScrollbarGap = scrollbarLeft - buttonRight, FullyVisibleHorizontally = bounds.Left >= 0 && bounds.Right <= presenter.ActualWidth + 0.5 };
        }).ToArray();
        var popupHandles = id == "employees-inline-hints" ? PopupSources().Select(x => x.Handle.ToInt64()).ToArray() : [];
        Require(id != "employees-inline-hints" || popupHandles.Length == 1, "Real employee hint popup remains visible at capture");
        var state = new { Phase = id, Kind = "HOST_SYNTHETIC", WindowHandle = handle.ToInt64(), PopupHandles = popupHandles, CloseId = closeId, Dpi = GetDpiForWindow(handle), ClientWidth = client.Right - client.Left, ClientHeight = client.Bottom - client.Top, CurrentCulture = System.Globalization.CultureInfo.CurrentCulture.Name, Geometry = "Public host geometry preset for paired rendering; not normal application defaults", ChooserEdges = chooserEdges, Controls = controls };
        measured.Add(state); Json(id + ".json", state); File.WriteAllText(Path.Combine(directory, id + ".ready"), "ready");
        await Until(() => File.Exists(Path.Combine(directory, id + ".release")), 60);
    }
    private static T Find<T>(DependencyObject root, string id) where T : FrameworkElement => All<T>(root).Single(x => AutomationProperties.GetAutomationId(x) == id);
    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    { if (root is T value) yield return value; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in All<T>(VisualTreeHelper.GetChild(root, i))) yield return child; }
    private static async Task Until(Func<bool> condition, int seconds = 10)
    { var watch = Stopwatch.StartNew(); while (!condition()) { if (watch.Elapsed.TotalSeconds >= seconds) throw new TimeoutException("Synthetic phase deadline"); await Task.Delay(25); } }
    private static IEnumerable<DependencyObject> Ancestors(DependencyObject child)
    { for (var parent = VisualTreeHelper.GetParent(child); parent is not null; parent = VisualTreeHelper.GetParent(parent)) yield return parent; }
    private static IEnumerable<HwndSource> PopupSources() => PresentationSource.CurrentSources.OfType<HwndSource>().Where(x => !x.IsDisposed && x.RootVisual is UIElement { IsVisible: true } root && All<ListBox>(root).Any(list => AutomationProperties.GetAutomationId(list).StartsWith("Found.Employees.Hints", StringComparison.Ordinal) && list.IsVisible && list.Items.Count > 0));
    private static void Require(bool condition, string invariant) { if (!condition) { failedInvariant = invariant; throw new InvalidOperationException(invariant); } }
    private static void Json(string file, object value) => File.WriteAllText(Path.Combine(directory, file), JsonSerializer.Serialize(value));
    private static SearchEditorOption Option(string name, IReadOnlyDictionary<string, string>? attributes = null) => new(0, name, attributes ?? new Dictionary<string, string>(), false);
    private static DocumentPropertySnapshot Snapshot() => new(1, 1, new(1, LongCaption, "Т-001", new(2026, 10, 3), false, string.Join(" ", Enumerable.Repeat("Синтетическое описание для визуальной проверки.", 9))), Audit, 1, 1, Audit, Audit, [new(1, 11, 0, 1, Audit, false), new(2, 12, 1, 1, Audit, true)], [], false, true, 0, DocumentPropertyFields.All);
    private static CatalogBrowser Browser(SimulatedCatalogStore store) => new(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
    private static SimulatedCatalogStore Catalog()
    {
        var lookups = Enum.GetValues<LookupKind>().ToDictionary(x => x, _ => (IReadOnlyList<LookupEntry>)[new(1, "Тестовый оператор с длинным синтетическим отображаемым именем"), new(2, "Тестовый получатель")]);
        return new([new(new(1001, 1, "Тестовый тип", LongCaption, "Т-001", Audit, "Синтетическое описание", true, null, ""), [1], [Audit]), new(new(1002, 1, "Тестовый тип", LongCaption, "Т-002", Audit, "Синтетическое описание", true, null, ""), [1], [Audit])], [new(1, null, LongCaption)], lookups, new(1, CatalogGrouping.None))
        { Links = [(1001, 1002), (1002, 1001)], SearchEmployeeDirectory = [new(1, "Тестовый оператор с длинным синтетическим отображаемым именем", 0, "Тестовый", "Оператор", "", "Test", "Operator"), new(2, "Тестовый получатель", 0, "Тестовый", "Получатель", "", "Test", "Recipient")] };
    }
    private sealed class RightsPort : IDocumentRightsReader
    {
        public Task<DocumentRightsPage?> ReadAsync(DocumentReadContext context, int id, PageRequest page, CancellationToken token) => Task.FromResult<DocumentRightsPage?>(new([new(1 + page.Offset, "Тестовый сотрудник с длинным отображаемым именем", true), new(2 + page.Offset, "Тестовый получатель", false)], page.Offset == 0));
    }
    /// <summary>Explicit immutable synthetic reads; every write fails closed and no external chooser is fabricated.</summary>
    private sealed class PropertyPorts : IDocumentPropertyStore, IDocumentPropertyPersonsReader, ISimilarDocumentReader, IDocumentPropertyInteraction, IDocumentSimilarityInteraction, IDocumentPropertySelectionInteraction
    {
        internal TaskCompletionSource? Hold;
        internal int Writes;
        public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token) { if (Hold is { } hold) await hold.Task.WaitAsync(token); return Snapshot(); }
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => Task.FromResult<DocumentPropertyFacts?>(new(1, true, false, true));
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) { Writes++; throw new InvalidOperationException("No host writes"); }
        public Task<DocumentPropertyPersonPage?> ReadAsync(DocumentReadContext context, int id, DateOnly? date, ImmutableArray<DocumentPropertyPersonIdentity> persons, PageRequest page, CancellationToken token) => Task.FromResult<DocumentPropertyPersonPage?>(new(persons.Select(x => new DocumentPropertyPersonDisplay(x.PersonId, x.Position, x.Locked, x.PersonId == 11 ? "Тестовая организация" : null, x.PersonId == 11 ? true : null)).ToImmutableArray(), false));
        public Task<SimilarDocumentPage?> ReadAsync(SimilarDocumentQuery query, PageRequest page, CancellationToken token) => Task.FromResult<SimilarDocumentPage?>(new([new(2, 1, LongCaption, "Тестовый тип", "Т-002", new(2026, 10, 3), Snapshot().Values.Description, false)], false));
        public Task<DocumentPropertyChoice> ConfirmAsync(DocumentPropertyReview review, DocumentPropertyIssue issue, CancellationToken token) => Task.FromResult(DocumentPropertyChoice.Cancel);
        public Task<SimilarDocumentDecision> ChooseAsync(SimilarDocumentsViewModel model, CancellationToken token) => Task.FromResult(new SimilarDocumentDecision(SimilarDocumentChoice.Cancel));
        public Task<LookupEntry?> ChooseTypeAsync(int id, CancellationToken token) => Task.FromResult<LookupEntry?>(null);
        public Task<ImmutableArray<int>?> ChoosePersonsAsync(ImmutableArray<int> ids, CancellationToken token) => Task.FromResult<ImmutableArray<int>?>(null);
        public Task ShowRightsAsync(DocumentReadContext context, int id, CancellationToken token) => Task.CompletedTask;
        public Task OpenDocumentAsync(DocumentReadContext context, int id, CancellationToken token) => Task.CompletedTask;
        public Task<DocumentPropertyLabels> ReadLabelsAsync(DocumentPropertySnapshot original, int typeId, CancellationToken token) => Task.FromResult(new DocumentPropertyLabels(LongCaption, "Тестовый создатель документа с длинным отображаемым именем", "Тестовый редактор документа"));
    }
}
