using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static SearchInitialFixture CreateSearchInitialFixture(Assembly assembly, string? output = null)
    {
        string state = Environment.GetEnvironmentVariable("DOCVIEW_QA_SEARCH_STATE") ?? "Empty";
        string xml = state switch
        {
            "Empty" => "<Options/>",
            "Filled" => "<Options title=\"A66 — заполненный поиск\"><Option name=\"КодДокумента\" value=\"666001\"/></Options>",
            "LongTitle" => "<Options title=\"A66 — длинное название запроса для проверки доступности полного заголовка при обычном, минимальном и широком размере окна поиска документа\"><Option name=\"КодДокумента\" value=\"666001\"/></Options>",
            _ => throw new ArgumentException("Search fixture state must be Empty, Filled or LongTitle.")
        };
        var ports = new EmptySearchPorts(); var adapter = new LegacySearchXmlAdapter();
        var controller = new FoundSearchViewModel(new FoundSearchService(ports, NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter),
            savedQueries: new SavedQueryService(ports, adapter, NullLogger<SavedQueryService>.Instance), criteriaEditor: new SearchCriteriaXmlEditor(adapter));
        string childMode = Environment.GetEnvironmentVariable("DOCVIEW_QA_SEARCH_CHILD") ?? "CancelOnly";
        if (childMode is not ("CancelOnly" or "DocumentCode")) throw new ArgumentException("Search child fixture must be CancelOnly or DocumentCode.");
        if (childMode == "DocumentCode" && (output is null || !Path.IsPathFullyQualified(output)))
            throw new ArgumentException("An owned absolute root output is required for actual child evidence.");
        var child = childMode == "DocumentCode" ? new SearchCriterionFixture(assembly, output!, controller) : null;
        Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit = child is null
            ? (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null) : child.EditAsync;
        Func<Window, FoundSearchViewModel, Task<bool>> cancelSave = (_, _) => Task.FromResult(false);
        var type = assembly.GetType("DocView.Presentation.Wpf.SourceSearchWindow", true)!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var window = (Window)Activator.CreateInstance(type, flags, null, [controller, xml, edit, cancelSave, false, false], null)!;
        return new(window, controller, ports, state, xml, child);
    }
    private sealed record SearchInitialFixture(Window Window, FoundSearchViewModel Controller, EmptySearchPorts Ports, string State, string AuthoredXml, SearchCriterionFixture? Child)
    {
        private object? summarySizingReadiness;
        internal Task DrainObservationsAsync() => Child?.DrainAsync() ?? Task.CompletedTask;
        internal async Task WaitReadyAsync()
        {
            var elapsed = Stopwatch.StartNew();
            while (Controller.IsBusy || Controller.CriteriaDocument is null)
            { if (elapsed.Elapsed > TimeSpan.FromSeconds(10) || !Window.IsVisible) throw new InvalidOperationException("Actual source Search initial criteria did not stabilize."); await Task.Delay(20); }
            if (Controller.CriteriaDocument.Options.Count != (State == "Empty" ? 0 : 1) || Controller.CriteriaCategory != 0 || Ports.ForbiddenCalls != 0)
                throw new InvalidOperationException("SourceSearch did not retain the explicitly authored fixture state.");
            if (State == "Filled") summarySizingReadiness = await WaitForSearchSummarySizingObservationAsync(Window);
        }
        internal object Facts() => new { State, Xml = AuthoredXml, ActualXml = Controller.CriteriaDocument?.Xml, CriteriaLoaded = Controller.CriteriaDocument is not null, CriteriaCategory = Controller.CriteriaCategory,
            SelectedCriteriaCount = Controller.CriteriaDocument?.Options.Count, Controller.IsBusy, Controller.SupportsCriteriaEditor, Controller.SupportsSavedQueries,
            ProviderReads = Ports.ReadCalls, ForbiddenEffectsAttempted = Ports.ForbiddenCalls, SqlCalls = 0, ActualWrites = 0,
            DisplayedConditions = Descendants(Window).OfType<CheckBox>().Where(control => AutomationProperties.GetAutomationId(control).StartsWith("Found.Option.", StringComparison.Ordinal))
                .Select(control => new { Id = AutomationProperties.GetAutomationId(control), Caption = control.Content as string, control.IsChecked, control.IsEnabled }).ToArray(),
            DisplayedSummary = Descendants(Window).OfType<Button>().Where(control => AutomationProperties.GetAutomationId(control).StartsWith("Found.Summary.", StringComparison.Ordinal))
                .Select(control => new { Id = AutomationProperties.GetAutomationId(control), Caption = SearchSummaryLinkText(control), control.IsEnabled }).ToArray(),
            ChildCriterionDelegate = Child is null ? "Cancel only; no lookup provider" : "Actual production SearchDocumentIdsWindow; pure SearchIdListDraft; other criterion families declined",
            CriterionChild = Child?.Facts(), SaveDialogDelegate = "Cancel only; no persistence authority",
            SummaryFontMetrics = SearchSummaryFontFacts(Window),
            SummarySizingReadiness = summarySizingReadiness,
            NormalApplicationComposition = false, BehaviorAcceptance = false };
    }
    private sealed class EmptySearchPorts : IFoundSearchStore, ISavedQueryStore
    {
        internal int ReadCalls, ForbiddenCalls;
        public Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token) { token.ThrowIfCancellationRequested(); ReadCalls++; return Task.FromResult(new FoundDocumentPage([], false)); }
        public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) { token.ThrowIfCancellationRequested(); ReadCalls++; return Task.FromResult(new SavedQueryPage([], false)); }
        public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token) { token.ThrowIfCancellationRequested(); ReadCalls++; return Task.FromResult<SavedQuerySnapshot?>(null); }
        public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token) => Denied<FoundSearchReceipt?>();
        public Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token) => Denied<FoundSearchReceipt?>();
        public Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token) => Denied<SavedQueryReceipt>();
        public Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token) => Denied<SavedQueryReceipt>();
        private Task<T> Denied<T>() { ForbiddenCalls++; return Task.FromException<T>(new InvalidOperationException("Initial visual fixture has no search/save/delete authority.")); }
    }
    private static object[] RuntimeControlFacts(Window window, bool includeUnidentifiedText = false)
    {
        var elements = Descendants(window).OfType<FrameworkElement>().Where(e => AutomationProperties.GetAutomationId(e).Length != 0 || includeUnidentifiedText && e is TextBlock).Take(2001).ToArray();
        if (elements.Length > 2000) throw new InvalidOperationException("Fixture runtime facts exceed the bounded visual budget.");
        return elements.Select((e, index) =>
        {
            var point = e == window ? new Point() : e.TranslatePoint(new Point(), window);
            Control? control = e as Control; TextBlock? text = e as TextBlock;
            return (object)new { Index = index, Id = AutomationProperties.GetAutomationId(e), FrameworkName = e.Name, Type = e.GetType().Name,
                Caption = text?.Text ?? (e as ContentControl)?.Content as string, AutomationName = AutomationProperties.GetName(e), e.ActualWidth, e.ActualHeight,
                BoundsClientDip = new { X = point.X, Y = point.Y, Width = e.ActualWidth, Height = e.ActualHeight }, e.IsVisible, Visibility = e.Visibility.ToString(), e.IsEnabled,
                e.Focusable, TabIndex = KeyboardNavigation.GetTabIndex(e), Margin = e.Margin.ToString(), Padding = control?.Padding.ToString(),
                FontFamily = control?.FontFamily.Source ?? text?.FontFamily.Source, FontSize = control?.FontSize ?? text?.FontSize, FontSizeDip = control?.FontSize ?? text?.FontSize,
                FontWeight = control?.FontWeight.ToString() ?? text?.FontWeight.ToString(),
                Checked = (e as ToggleButton)?.IsChecked, SelectedIndex = (e as Selector)?.SelectedIndex, ItemCount = (e as ItemsControl)?.Items.Count };
        }).ToArray();
    }
    private static object[] ReviewedViewSourcePins(string mode)
    {
        string[] relatives = mode switch
        {
            "ArchiveInitial" => ["src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.cs", "src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.Layout.cs", "src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.Directories.cs", "src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.Persons.cs", "src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveWindow.Lifetime.cs", "src/DocView.Presentation.Core/DocumentSave/DocumentSaveViewModel.cs", "src/DocView.Presentation.Core/DocumentSave/DocumentSaveDialogServices.cs"],
            "SearchInitial" => ["src/DocView.Presentation.Wpf/Search/SourceSearchWindow.cs", "src/DocView.Presentation.Wpf/Search/SearchCategoryPanel.cs", "src/DocView.Presentation.Wpf/Search/LegacySearchVisuals.cs", "src/DocView.Presentation.Wpf/Search/SearchDocumentIdsWindow.cs", "src/DocView.Presentation.Core/Search/SearchIdListDraft.cs", "src/DocView.Presentation.Core/Search/SearchDocumentCodeSummary.cs", "src/DocView.Presentation.Wpf/Search/SearchCodeSummaryView.cs", "src/DocView.Presentation.Wpf/Search/LegacySearchSummaryMeasurement.cs"],
            "DiskInitial" => ["src/DocView.Presentation.Wpf/DocumentOutput/ImageOutputWindow.cs", "src/DocView.Presentation.Core/DocumentOutput/ImageOutputViewModel.cs", "src/DocView.Application/DocumentOutput/ImageOutputWorkspaceContracts.cs", "src/DocView.Presentation.Wpf/DocumentOutput/OutputNameWindow.cs", "src/DocView.Presentation.Wpf/DocumentEditor/OutputEditorChrome.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Menus.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Navigation.cs", "src/DocView.Presentation.Wpf/DocumentEditor/OutputPageNumberWidth.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.OutputLayout.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.OutputChrome.cs", "src/DocView.Presentation.Wpf/DocumentEditor/OutputEditorLayout.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.cs"],
            "EmailInitial" => ["src/DocView.Presentation.Wpf/DocumentOutput/ImageOutputWindow.cs", "src/DocView.Presentation.Core/DocumentOutput/ImageOutputViewModel.cs", "src/DocView.Presentation.Core/Mail/MailComposeViewModel.cs", "src/DocView.Presentation.Wpf/DocumentOutput/MailRichTextEditor.cs", "src/DocView.Application/DocumentOutput/ImageOutputWorkspaceContracts.cs", "src/DocView.Presentation.Wpf/DocumentOutput/OutputNameWindow.cs", "src/DocView.Presentation.Wpf/DocumentEditor/OutputEditorChrome.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Menus.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Navigation.cs", "src/DocView.Presentation.Wpf/DocumentEditor/OutputPageNumberWidth.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.OutputLayout.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.OutputChrome.cs", "src/DocView.Presentation.Wpf/DocumentEditor/OutputEditorLayout.cs", "src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.cs"],
            _ => ["src/DocView.Presentation.Wpf/DocumentSave/NativeSaveArchiveWindow.cs"]
        };
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (relatives.All(relative => File.Exists(Path.Combine(directory.FullName, relative))))
                return relatives.Select(relative => (object)new { Path = relative, Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory.FullName, relative)))),
                    Meaning = "Audited source pin; separate product assembly hash is authoritative runtime binary pin; code equivalence is not inferred from paths alone" }).ToArray();
        }
        throw new InvalidOperationException("Run the diagnostic host from this repository's tool output so the exact audited view source can be pinned.");
    }
}
