using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Finite detached-layout stress probe for B-UI-05, without showing a Window or opening a native popup.</summary>
/// <remarks>Creates real Views with synthetic public ports. Text stress is injected into presentation elements,
/// not controller state. Measure/Arrange and raster scale checks are SIMULATED_LAYOUT, never native GUI/DPI
/// acceptance. Parent supervisor owns the process deadline and actual exit; no SQL or user input is used.</remarks>
internal static class DialogAdaptationLayoutProbe
{
    private static readonly Assembly Views = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll"));
    private static readonly List<object> owned = [];
    private static readonly string LongCaption = string.Join(" / ", Enumerable.Repeat("Синтетический длинный раздел", 12));
    private static readonly string Stress = string.Join(" ", Enumerable.Repeat("Синтетическое длинное сообщение о состоянии. Полный текст должен оставаться доступным.", 12));
    private static string current = "startup";
    private static int mutations;
    private sealed record Scenario(string Name, string View, double Width, double Height, Func<Window> Create);
    private sealed record Command(string Id, string Caption, bool Enabled, bool Default, bool Cancel, int TabIndex, double X, double Y, double Width, double Height);

    [STAThread]
    private static int Main(string[] args)
    {
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _ = application.Dispatcher.InvokeAsync(async () => application.Shutdown(await RunAsync(args)));
        return application.Run();
    }

    private static async Task<int> RunAsync(string[] args)
    {
        string directory = args[0];
        bool final = args[1] == "after";
        var results = new List<object>();
        try
        {
            foreach (var scenario in Scenarios())
            {
                current = scenario.Name;
                // Fixture queues finish before a View subscribes; their public in-memory reads do not
                // need a GUI synchronization context. The actual layout continuation remains on this STA.
                var previousContext = SynchronizationContext.Current;
                Window window;
                try { SynchronizationContext.SetSynchronizationContext(null); window = scenario.Create(); }
                finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
                if (window.IsVisible || new WindowInteropHelper(window).Handle != IntPtr.Zero) throw new InvalidOperationException();
                var root = (FrameworkElement)window.Content;
                // Window chrome is deliberately outside this detached client-layout probe.
                var size = new Size(scenario.Width, scenario.Height);
                root.Measure(size); root.Arrange(new Rect(size)); root.UpdateLayout();
                // DataGrid star columns and binding/layout callbacks are deferred even without an HWND.
                // Yield asynchronously to a finite worker's dispatcher instead of a nested DoEvents loop.
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                root.UpdateLayout();
                foreach (var text in Walk(root).OfType<TextBlock>().Where(x => AutomationProperties.GetAutomationId(x).EndsWith(".Status", StringComparison.Ordinal)))
                    text.SetCurrentValue(TextBlock.TextProperty, Stress);
                if (scenario.View == "SourceSearchWindow") PopulateSummary(root);
                root.Measure(size); root.Arrange(new Rect(size)); root.UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                root.UpdateLayout();
                bool wrappedRowReachable = true;
                if (scenario.View == "SourceSearchWindow")
                {
                    var summary = Walk(root).OfType<ListBox>().Single(x => AutomationProperties.GetAutomationId(x) == "Found.Summary");
                    var viewer = Walk(summary).OfType<ScrollViewer>().Single();
                    var firstRow = summary.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
                    if (viewer.ActualHeight <= 0 || firstRow is null) wrappedRowReachable = false;
                    else if (firstRow.ActualHeight > viewer.ActualHeight)
                    {
                        viewer.ScrollToEnd();
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        root.UpdateLayout();
                        wrappedRowReachable = viewer.VerticalOffset > 0;
                        viewer.ScrollToHome();
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        root.UpdateLayout();
                    }
                }
                var commands = Walk(root).OfType<Button>().Where(x => AutomationProperties.GetAutomationId(x).Length > 0).Select(x =>
                {
                    var bounds = x.TransformToAncestor(root).TransformBounds(new Rect(x.RenderSize));
                    return new Command(AutomationProperties.GetAutomationId(x), x.Content?.ToString() ?? "", x.IsEnabled, x.IsDefault, x.IsCancel, KeyboardNavigation.GetTabIndex(x), bounds.X, bounds.Y, bounds.Width, bounds.Height);
                }).ToArray();
                bool buttonsFit = commands.All(x => x.X >= -1 && x.Y >= -1 && x.Width >= 24 && x.Height >= 12 && x.X + x.Width <= size.Width + 1 && x.Y + x.Height <= size.Height + 1);
                var listSizes = Walk(root).OfType<ListBox>().Where(x => AutomationProperties.GetAutomationId(x).Length > 0)
                    .Select(x => new { Id = AutomationProperties.GetAutomationId(x), x.ActualWidth, x.ActualHeight, Virtualized = VirtualizingPanel.GetIsVirtualizing(x), Horizontal = ScrollViewer.GetHorizontalScrollBarVisibility(x).ToString() }).ToArray();
                var gridSizes = Walk(root).OfType<DataGrid>().Select(x => new { Id = AutomationProperties.GetAutomationId(x), x.ActualWidth, x.ActualHeight }).ToArray();
                bool listsFit = listSizes.All(x => x.ActualHeight >= 24 && x.ActualWidth >= 50 && x.Virtualized) && gridSizes.All(x => x.ActualHeight >= 24 && x.ActualWidth >= 50);
                bool tooltipCaptionsWrap = true;
                foreach (var tip in Walk(root).OfType<TextBlock>().Where(x => x.Text.Length > 100).Select(x => x.ToolTip).OfType<ToolTip>())
                {
                    tip.Measure(new Size(600, 400)); tip.Arrange(new Rect(tip.DesiredSize)); tip.UpdateLayout();
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    var captions = Walk(tip).OfType<TextBlock>().Where(x => x.Text.Length > 100).ToArray();
                    tooltipCaptionsWrap &= captions.Length > 0 && captions.All(x => x.TextWrapping == TextWrapping.Wrap && x.ActualHeight > 24);
                }
                var messages = Walk(root).OfType<TextBlock>().Where(x => AutomationProperties.GetAutomationId(x).EndsWith(".Status", StringComparison.Ordinal))
                    .Select(x => new { Id = AutomationProperties.GetAutomationId(x), x.ActualHeight, FullTooltip = Equals(x.ToolTip is ToolTip tip ? tip.Content : x.ToolTip, x.Text), Bounded = double.IsFinite(x.MaxHeight) }).ToArray();
                bool summaryWraps = scenario.View != "SourceSearchWindow" || listSizes.Single(x => x.Id == "Found.Summary").Horizontal == "Disabled";
                bool noNative = new WindowInteropHelper(window).Handle == IntPtr.Zero && !window.IsVisible && !PresentationSource.CurrentSources.OfType<HwndSource>().Any();
                if (!noNative) throw new InvalidOperationException();
                foreach (int percent in new[] { 100, 125, 150, 200 })
                {
                    double scale = percent / 100d;
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                    var surface = new DrawingVisual();
                    using (var drawing = surface.RenderOpen())
                    {
                        drawing.DrawRectangle(window.Background ?? SystemColors.ControlBrush, null, new Rect(size));
                        drawing.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect((Point)VisualTreeHelper.GetOffset(root), root.RenderSize));
                    }
                    bitmap.Render(surface);
                    // Export one comparable raster per changed layout; higher scales remain explicit simulated checks.
                    if (percent == 100)
                    {
                        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(directory, scenario.Name + ".png")); encoder.Save(file);
                    }
                    if (bitmap.PixelWidth != (int)Math.Ceiling(size.Width * scale) || bitmap.PixelHeight != (int)Math.Ceiling(size.Height * scale)) throw new InvalidOperationException();
                }
                bool fullMessages = messages.All(x => x.Bounded && x.FullTooltip);
                bool fixedLayout = buttonsFit && listsFit && summaryWraps && fullMessages && wrappedRowReachable && tooltipCaptionsWrap;
                results.Add(new { scenario.Name, scenario.View, Kind = "SIMULATED_LAYOUT", scenario.Width, scenario.Height, ButtonsFit = buttonsFit, ListsFit = listsFit, SummaryWraps = summaryWraps, WrappedRowReachable = wrappedRowReachable, TooltipCaptionsWrap = tooltipCaptionsWrap, NoNativeWindow = noNative, Commands = commands, Lists = listSizes, Grids = gridSizes, Messages = messages, FixedLayout = fixedLayout });
                if (final && !fixedLayout) throw new InvalidOperationException();
            }
            foreach (var resource in Enumerable.Reverse(owned))
            {
                if (resource is IAsyncDisposable asyncDisposable) await asyncDisposable.DisposeAsync();
                else if (resource is IDisposable disposable) disposable.Dispose();
            }
            if (mutations != 0) throw new InvalidOperationException();
            File.WriteAllText(Path.Combine(directory, "layout-result.json"), JsonSerializer.Serialize(new { Success = true, Kind = "SIMULATED_LAYOUT", SourceSha = args[2], Gui = false, Sql = false, Mutations = mutations, NativeAcceptance = false, SimulatedScalePercent = new[] { 100, 125, 150, 200 }, Cases = results }));
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(directory, "first-failure.json"), JsonSerializer.Serialize(new { Success = false, Kind = "SIMULATED_LAYOUT", Scenario = current, FailureType = error.GetType().Name, Cases = results }));
            return 1;
        }
    }

    private static IEnumerable<Scenario> Scenarios()
    {
        yield return new("catalog-share-long", "CatalogShareWindow", 414, 350, () => Create("CatalogShareWindow", Own(new CatalogViewModel(Browser())), LongCaption, 2));
        yield return new("folder-delete-long", "FolderDeleteWindow", 514, 400, () => Create("FolderDeleteWindow", Own(new FolderDeleteViewModel(Node(), new(Archive(), NullLogger<FolderDeleter>.Instance)))));
        yield return new("folder-move-minimum", "FolderMoveWindow", 444, 301, () =>
        {
            var source = Node(); var root = new FolderNode(new(1), "Тестовое дерево", [source, new(new(1, 12), LongCaption, [], true)], true);
            return Create("FolderMoveWindow", Own(new FolderMoveViewModel(source, [root], new(Archive(), NullLogger<FolderMover>.Instance))));
        });
        yield return new("folder-rules-minimum", "FolderRulesWindow", 407, 261, () =>
        {
            var view = Create("FolderRulesWindow", Rules(), Lookups(), Documents());
            // Detached presentation stress row; no private controller-state edit or View command.
            LogicalGrid(view).ItemsSource = new[] { new FolderRuleSnapshot(1, new(1, 11), new(LongCaption[..250], MessageText: "Тест"), 1, new(2026, 10, 7)) };
            return view;
        });
        yield return new("folder-rule-editor-minimum", "FolderRuleEditorWindow", 614, 421, () =>
        {
            var model = Rules(); return Create("FolderRuleEditorWindow", model, model.BeginEdit(), Lookups(), Documents());
        });
        yield return new("folder-rule-apply-minimum", "FolderRuleApplyWindow", 304, 351, () =>
        {
            var archive = Archive(); var service = new FolderRuleService(archive, archive, archive, NullLogger<FolderRuleService>.Instance);
            var model = Own(new FolderRulesViewModel(new(1, 11), LongCaption, service, new(archive, NullLogger<ArchiveBrowser>.Instance)));
            // In-memory fixture seed only; no View action, production write or SQL fixture.
            service.SaveAsync(new(1, 11), new("Тестовое правило", MessageText: "Тест"), null, default).GetAwaiter().GetResult();
            model.LoadAsync().GetAwaiter().GetResult(); model.BeginApplyAsync(model.Items[0]).GetAwaiter().GetResult();
            return Create("FolderRuleApplyWindow", model);
        });
        yield return new("shared-access-minimum", "SharedFolderAccessWindow", 314, 291, () =>
        {
            var archive = Archive(); var model = Own(new SharedFolderCommandsViewModel(new(new SimulatedSharedFolderStore(archive), new Grants(), NullLogger<SharedFolderService>.Instance), new(1, 11)));
            model.LoadAsync().GetAwaiter().GetResult(); return Create("SharedFolderAccessWindow", model, LongCaption, (Func<string, LookupViewModel>)(text => Own(new LookupViewModel(Browser(), LookupKind.Employee, text))));
        });
        yield return new("source-search-minimum", "SourceSearchWindow", 512, 417, () =>
        {
            var adapter = new LegacySearchXmlAdapter(); var model = Own(new FoundSearchViewModel(new(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter), criteriaEditor: new SearchCriteriaXmlEditor(adapter)));
            model.LoadCriteriaAsync("<Options><Option name='Название' value='Тест'/></Options>").GetAwaiter().GetResult();
            Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit = (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
            Func<Window, FoundSearchViewModel, Task<bool>> save = (_, _) => Task.FromResult(false);
            var view = Create("SourceSearchWindow", model, model.CriteriaDocument!.Xml, edit, save, false, false);
            view.GetType().GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, [typeof(bool)], null)!.Invoke(view, [true]); return view;
        });
        yield return new("document-type-status", "DocumentTypePickerWindow", 538, 471, () => Create("DocumentTypePickerWindow", Own(new DocumentTypePickerViewModel(Browser())), true));
        yield return new("type-selection-status", "TypeSelectionWindow", 410, 151, () =>
        {
            var model = Own(new LookupViewModel(Browser(), LookupKind.DocumentType, "1")); model.Selected.Add(new(2, LongCaption)); return Create("TypeSelectionWindow", model);
        });
        yield return new("decision-prompt-long", "SearchDecisionWindow", 414, 350, () => Create("SearchDecisionWindow", Stress, ""));
        yield return new("decision-review-long", "SearchDecisionWindow", 504, 261, () => Create("SearchDecisionWindow", Stress, string.Join(Environment.NewLine, Enumerable.Repeat("<Option name='Синтетическое условие' value='Тест'/>", 20))));
    }

    private static void PopulateSummary(FrameworkElement root)
    {
        var summary = Walk(root).OfType<ListBox>().Single(x => AutomationProperties.GetAutomationId(x) == "Found.Summary");
        var type = Views.GetType("DocView.Presentation.Wpf.SourceSearchWindow+SummaryRow", true)!;
        var option = new SearchEditorOption(0, "Название", new Dictionary<string, string> { ["value"] = "Тест" }, false);
        summary.ItemsSource = new[] { Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [option, LongCaption, true], null)! };
    }
    private static DataGrid LogicalGrid(Window window)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(407, 261)); root.Arrange(new Rect(0, 0, 407, 261)); root.UpdateLayout();
        return Walk(root).OfType<DataGrid>().Single();
    }
    private static Window Create(string name, params object?[] arguments) => (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf." + name, true)!, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;
    private static T Own<T>(T value) where T : class { owned.Add(value); return value; }
    private static FolderNode Node() => new(new(1, 11), LongCaption, [], true);
    private static SimulatedArchiveReader Archive() => new();
    private static CatalogBrowser Browser()
    {
        var store = Own(new SimulatedCatalogStore([], [new(1, null, LongCaption)], Enum.GetValues<LookupKind>().ToDictionary(x => x, _ => (IReadOnlyList<LookupEntry>)[new(1, LongCaption)]), new(1, CatalogGrouping.None)));
        return new(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
    }
    private static FolderRulesViewModel Rules()
    {
        var archive = Archive(); return Own(new FolderRulesViewModel(new(1, 11), LongCaption, new(archive, archive, archive, NullLogger<FolderRuleService>.Instance), new(archive, NullLogger<ArchiveBrowser>.Instance)));
    }
    private static Func<LookupKind, string, LookupViewModel> Lookups() => (kind, text) => Own(new LookupViewModel(Browser(), kind, text));
    private static Func<Window, string, CancellationToken, Task<DocumentDetails?>> Documents() => (_, _, _) => Task.FromResult<DocumentDetails?>(null);
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        if (root is UIElement { Visibility: not Visibility.Visible }) yield break;
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private sealed class Grants : ISharedGrantStore
    {
        public Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token) => Task.FromResult<IReadOnlyList<SharedFolderGrant>?>([new(1, folder, 2, LongCaption, SharedFolderAccess.ReadOnly, 1, new(2026, 10, 7, 0, 0, 0, DateTimeKind.Utc))]);
        public Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token) { mutations++; throw new InvalidOperationException(); }
    }
}
