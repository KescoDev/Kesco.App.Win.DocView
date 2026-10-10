using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static readonly List<object> fixtureOwners = [];
    private static readonly List<object> completedCases = [];
    private static readonly string LongName = string.Join(" ", Enumerable.Repeat("Синтетическое длинное название", 8));
    private static T Own<T>(T value) where T : class { fixtureOwners.Add(value); return value; }
    private static SearchEditorOption Option(string name, string value = "") => new(0, name, new Dictionary<string, string> { ["value"] = value }, false);
    private static Window View(string name, params object?[] args)
    {
        var type = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf." + name, true)!;
        var constructors = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var constructor = constructors.Single(candidate =>
        {
            var parameters = candidate.GetParameters();
            return parameters.Length >= args.Length && parameters.Skip(args.Length).All(parameter => parameter.IsOptional) &&
                parameters.Take(args.Length).Select((parameter, index) => args[index] is null || parameter.ParameterType.IsInstanceOfType(args[index])).All(match => match);
        });
        var supplied = args.Concat(constructor.GetParameters().Skip(args.Length).Select(parameter => parameter.DefaultValue)).ToArray();
        return (Window)constructor.Invoke(supplied);
    }

    private static int Remaining(string mode)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, args) =>
        {
            File.WriteAllText(Path.Combine(directory, "dispatcher-failure.json"), JsonSerializer.Serialize(new
            {
                Scenario = scenario,
                Type = args.Exception.GetType().Name,
                Methods = new System.Diagnostics.StackTrace(args.Exception).GetFrames().Select(x => x.GetMethod()?.DeclaringType?.Name + "." + x.GetMethod()?.Name).Take(12).ToArray()
            }));
        };
        _ = app.Dispatcher.InvokeAsync(async () =>
        {
#if DOCVIEW_POLISH_LANGUAGE
            using var languageScope = await CreateLanguageScopeAsync(app);
#endif
            Exception? failure = null;
            try
            {
                switch (mode)
                {
                    case "search": await SearchCases(); break;
                    case "people": await PeopleCases(); break;
                    case "catalog": await CatalogCases(); break;
                    case "folders": await FolderCases(); break;
                    case "metadata": await MetadataCases(); break;
                    case "panes": await PaneCases(); break;
                }
            }
            catch (Exception error) { failure = error; }
            finally
            {
                foreach (var window in app.Windows.Cast<Window>().ToArray()) window.Close();
                foreach (var owner in Enumerable.Reverse(fixtureOwners))
                    if (owner is IAsyncDisposable asyncOwner) await asyncOwner.DisposeAsync();
                    else if (owner is IDisposable disposable) disposable.Dispose();
            }
            var result = new
            {
                RuntimeProofSuccess = failure is null,
                Scenario = scenario,
                FailureType = failure?.GetType().Name,
                FailureMethods = failure is null ? [] : new System.Diagnostics.StackTrace(failure).GetFrames().Select(x => x.GetMethod()?.DeclaringType?.Name + "." + x.GetMethod()?.Name).Take(6).ToArray(),
                InnerType = failure?.InnerException?.GetType().Name,
                Cases = completedCases,
                Sql = false,
                NativeTransport = false
            };
            File.WriteAllText(Path.Combine(directory, "cases.json"), JsonSerializer.Serialize(result));
            Console.WriteLine(JsonSerializer.Serialize(result)); app.Shutdown(failure is null ? 0 : 1);
        });
        return app.Run();
    }

    private static async Task Case(string name, string view, params object?[] arguments)
    {
        scenario = name;
        var window = View(view, arguments);
        Window? keyboardOwner = null;
        if (view == "SearchNumberWindow")
        {
            keyboardOwner = new Window { Content = new System.Windows.Controls.TextBox { Text = "Synthetic owner" }, Width = 280, Height = 100 };
            keyboardOwner.Show();
            ((System.Windows.Controls.TextBox)keyboardOwner.Content).Focus();
            window.Owner = keyboardOwner;
        }
        window.Show();
        // Public IsBusy contracts only; no private state injection or synthetic visual replacement.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        await Task.Delay(180, deadline.Token);
        while (arguments.Where(x => x is not null).Any(x => x!.GetType().GetProperty("IsBusy")?.GetValue(x) is true))
            await Task.Delay(30, deadline.Token);
        await CaptureOwnedAsync(window);
        if (arguments.FirstOrDefault() is DocumentPropertiesViewModel properties && properties.EditCommand.CanExecute(null))
        {
            await properties.EditCommand.ExecuteAsync(); scenario = name + "-editing";
            await CaptureOwnedAsync(window);
            var date = Descendants((FrameworkElement)window.Content).OfType<System.Windows.Controls.DatePicker>().First();
            date.Text = "не дата";
            ((FrameworkElement)window.Content).MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Next));
            await SettleAsync(window); scenario = name + "-validation";
            Capture(window, "validation");
            if (!properties.DateInputError || properties.SaveCommand.CanExecute(null)) throw new InvalidOperationException("Invalid date was not rejected.");
        }
        bool? enterClosed = null;
        if (view == "SearchNumberWindow" && GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(window).Handle)
        {
            Descendants((FrameworkElement)window.Content).OfType<System.Windows.Controls.TextBox>().First(x => x.IsEnabled).Focus();
            await KeyAsync(window, 0x0D); enterClosed = !window.IsVisible;
            if (enterClosed != true) throw new InvalidOperationException("Search number default Enter failed.");
        }
        using var closeDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        bool nativeEscape = window.IsVisible && GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (nativeEscape) await KeyAsync(window, 0x1B);
        await Task.Delay(80, closeDeadline.Token);
        bool escapeClosed = !window.IsVisible;
        string closeRoute = nativeEscape && escapeClosed ? "NativeEscape" : "WindowClose";
        if (window.IsVisible)
        {
            var buttons = Descendants((FrameworkElement)window.Content).OfType<System.Windows.Controls.Button>().Where(x => x.IsVisible && x.IsEnabled).ToArray();
            var cancel = buttons.FirstOrDefault(x => x.Content is string text && text == "Закрыть")
                ?? buttons.FirstOrDefault(x => x.IsCancel)
                ?? buttons.FirstOrDefault(x => x.Content is string text && text == "Отмена");
            if (cancel is not null && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(cancel)?.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke) is System.Windows.Automation.Provider.IInvokeProvider invoke)
            { closeRoute = "UIA Cancel/Close"; invoke.Invoke(); }
            else window.Close();
        }
        while (window.IsVisible) await Task.Delay(20, closeDeadline.Token);
        bool? ownerFocusReturned = null;
        if (keyboardOwner is not null)
        {
            await Task.Delay(100, closeDeadline.Token);
            ownerFocusReturned = keyboardOwner.IsActive && keyboardOwner.IsKeyboardFocusWithin;
            keyboardOwner.Close();
        }
        completedCases.Add(new { Scenario = name, View = view, NativeEscape = nativeEscape, EscapeClosed = escapeClosed, CloseRoute = enterClosed == true ? "NativeEnter" : closeRoute, EnterClosed = enterClosed, OwnerFocusReturned = ownerFocusReturned, ActualClosed = true });
    }

    private static CatalogBrowser FixtureCatalog()
    {
        var store = Own(new SimulatedCatalogStore([], [new(1, null, LongName)],
            Enum.GetValues<LookupKind>().ToDictionary(x => x, _ => (IReadOnlyList<LookupEntry>)
                Enumerable.Range(1, 8).Select(i => new LookupEntry(i, LongName + i)).ToArray()), new(1, CatalogGrouping.None)));
        return new(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
    }

    private static async Task SearchCases()
    {
        await Case("choice-format", "SearchChoiceWindow", Option("Image.ТипФайлаИзображения", "3"));
        await Case("choice-transport", "SearchChoiceWindow", Option("Image.SpreadOutHow", "5"));
        await Case("description-long", "SearchDescriptionWindow", Option("Описание", LongName));
        await Case("ids-selected", "SearchDocumentIdsWindow", "1001,1002");
        await Case("number-long", "SearchNumberWindow", Option("Номер", LongName));
        await Case("text-long", "SearchTextWindow", Option("Название", LongName));
        await Case("text-free", "SearchTextWindow", Option("СтрокаПоиска", LongName));
        await Case("interval-date", "SearchIntervalWindow", new SearchEditorOption(0, "Дата", new Dictionary<string, string> { ["min"] = "01.10.2026", ["max"] = "08.10.2026" }, false), new DateTime(2026, 10, 8));
        await Case("interval-number", "SearchIntervalWindow", new SearchEditorOption(0, "СуммаДокумента", new Dictionary<string, string> { ["min"] = "12", ["max"] = "24" }, false), new DateTime(2026, 10, 8));
        await Case("decision-long", "SearchDecisionWindow", LongName + LongName, "");
        await Case("decision-details", "SearchDecisionWindow", "Часть условий не поддерживается. Продолжить поиск без этих ограничений?", string.Join(Environment.NewLine, Enumerable.Repeat(LongName, 8)));
    }

    private static async Task PeopleCases()
    {
        var browser = FixtureCatalog();
        Func<Window, SearchEmployeeChooserRequest, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> employees = (_, _, _) => Task.FromResult<IReadOnlyList<LookupEntry>?>(null);
        await Case("employees-single", "SearchEmployeesWindow", Option("Document.ChangedBy", "1"), browser, employees);
        await Case("employees-pair", "SearchEmployeesWindow", Option("Message.FromTo.Employees", "1"), browser, employees);
        Func<Window, string, CancellationToken, Task<IReadOnlyList<LookupEntry>?>> people = (_, _, _) => Task.FromResult<IReadOnlyList<LookupEntry>?>(null);
        Func<int, CancellationToken, Task> card = (_, _) => Task.CompletedTask;
        await Case("persons", "SearchPersonsWindow", Option("ЛицаКонтрагенты", "1"), browser, people, card);
        await Case("printed-forms", "SearchPrintedFormsWindow", Option("ПечатнаяФорма", "1"), browser);
        await Case("storage", "SearchStorageWindow", Option("Image.Хранилище", "1"), browser);
        var found = new SimulatedFoundSearchStore([]);
        Func<Window, string, CancellationToken, Task<DocumentDetails?>> document = (_, _, _) => Task.FromResult<DocumentDetails?>(null);
        await Case("linked-document", "SearchLinkedDocumentWindow", Option("СвязанСДокументом", "1001"), new SearchResultsBrowser(new SimulatedSearchResultsReader(found, new Dictionary<int, ISavedQueryStore>(), []), NullLogger<SearchResultsBrowser>.Instance), 1, document);
    }

    private static async Task CatalogCases()
    {
        var browser = FixtureCatalog();
        var pageType = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.CatalogPreferencesPage", true)!;
        foreach (string page in new[] { "Grouping", "DocumentDate" })
            await Case("preferences-" + page, "CatalogPreferencesWindow", new CatalogPreferences(1, CatalogGrouping.PersonType), Enum.Parse(pageType, page));
        var catalog = Own(new CatalogViewModel(browser)); await catalog.InitializeSessionAsync();
        await Case("catalog-share-long", "CatalogShareWindow", catalog, LongName, 2);
        await Case("organization", "CurrentOrganizationWindow", Own(new LookupViewModel(browser, LookupKind.Person, "1")));
        foreach (bool flags in new[] { true, false })
            await Case("type-picker-" + flags, "DocumentTypePickerWindow", Own(new DocumentTypePickerViewModel(browser)), flags);
        await Case("printed-form-picker", "PrintedFormPickerWindow", Own(new PrintedFormPickerViewModel(browser)));
        await Case("storage-picker", "StoragePickerWindow", Own(new StoragePickerViewModel(browser)), (int?)1);
        await Case("type-selection", "TypeSelectionWindow", Own(new LookupViewModel(browser, LookupKind.DocumentType, "1", LookupValueFormat.Types)));
        foreach (var kind in new[] { LookupKind.Accounting, LookupKind.FinancialType })
            await Case("single-" + kind, "SearchSingleCatalogWindow", Own(new LookupViewModel(browser, kind, "1", multiple: false)));
    }

    private static async Task FolderCases()
    {
        var archive = new SimulatedArchiveReader();
        var source = new FolderNode(new(1, 11), LongName, [], true);
        var root = new FolderNode(new(1), "Тестовый архив", [source, new(new(1, 12), "Другая папка", [], true)], true);
        await Case("folder-create", "FolderNameWindow", Own(new FolderCreateViewModel(root, new(archive, NullLogger<FolderCreator>.Instance))), true, NullLogger.Instance);
        await Case("folder-rename", "FolderNameWindow", Own(new FolderRenameViewModel(source, new(archive, NullLogger<FolderRenamer>.Instance))), false, NullLogger.Instance);
        await Case("folder-delete-long", "FolderDeleteWindow", Own(new FolderDeleteViewModel(source, new(archive, NullLogger<FolderDeleter>.Instance))));
        await Case("folder-move", "FolderMoveWindow", Own(new FolderMoveViewModel(source, [root], new(archive, NullLogger<FolderMover>.Instance))));
        var browser = FixtureCatalog();
        Func<LookupKind, string, LookupViewModel> lookups = (kind, value) => Own(new LookupViewModel(browser, kind, value));
        Func<Window, string, CancellationToken, Task<DocumentDetails?>> documents = (_, _, _) => Task.FromResult<DocumentDetails?>(null);
        FolderRulesViewModel Rules() => Own(new FolderRulesViewModel(new(1, 11), LongName, new(archive, archive, archive, NullLogger<FolderRuleService>.Instance), new(archive, NullLogger<ArchiveBrowser>.Instance)));
        await Case("rules-empty", "FolderRulesWindow", Rules(), lookups, documents);
        var edit = Rules(); var draft = edit.BeginEdit(); draft.Name = LongName;
        await Case("rule-edit", "FolderRuleEditorWindow", edit, draft, lookups, documents);
        var ruleService = new FolderRuleService(archive, archive, archive, NullLogger<FolderRuleService>.Instance);
        await ruleService.SaveAsync(new(1, 11), new("Синтетическое правило", MessageText: "Тест"), null, default);
        var apply = Rules(); await apply.LoadAsync(); await apply.BeginApplyAsync(apply.Items[0]);
        await Case("rule-apply", "FolderRuleApplyWindow", apply);
        var shared = new SimulatedSharedFolderStore(archive);
        await Case("shared-access", "SharedFolderAccessWindow", Own(new SharedFolderCommandsViewModel(new(shared, shared, NullLogger<SharedFolderService>.Instance), new(1, 11))), LongName,
            (Func<string, LookupViewModel>)(value => Own(new LookupViewModel(browser, LookupKind.Employee, value))));
        var adapter = new LegacySearchXmlAdapter();
        const string xml = "<Options><Option name='Название' value='Синтетический'/></Options>";
        var saved = Own(new SimulatedSavedQueryStore([new(1, LongName, xml)]));
        var found = Own(new FoundSearchViewModel(new(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter),
            savedQueries: new(saved, adapter, NullLogger<SavedQueryService>.Instance), criteriaEditor: new SearchCriteriaXmlEditor(adapter)));
        await found.OpenSavedAsync(1); await found.LoadCriteriaAsync(xml);
        await Case("saved-query-name", "SearchQueryNameWindow", found);
        var saveAs = Own(new FoundSearchViewModel(new(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter),
            savedQueries: new(saved, adapter, NullLogger<SavedQueryService>.Instance), criteriaEditor: new SearchCriteriaXmlEditor(adapter)));
        await saveAs.OpenSavedAsync(1); await saveAs.LoadCriteriaAsync(xml);
        await Case("saved-query-save-as", "SearchSaveAsWindow", saveAs);
        foreach (bool review in new[] { false, true })
        {
            var search = Own(new FoundSearchViewModel(new(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter), criteriaEditor: new SearchCriteriaXmlEditor(adapter)));
            await Case("source-search-" + review, "SourceSearchWindow", search, xml,
                (Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>>)((_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null)),
                (Func<Window, FoundSearchViewModel, Task<bool>>)((_, _) => Task.FromResult(false)), review, false);
        }
    }
}
