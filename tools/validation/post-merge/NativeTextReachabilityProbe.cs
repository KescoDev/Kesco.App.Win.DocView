using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Read-only native last-line checks omitted by the existing twelve-state AFTER fixture.</summary>
/// <remarks>Uses exact merged product assemblies and real Views. Synthetic text is presentation-only;
/// scrolling is programmatic on a visible HWND, not a claim of keyboard or native DPI parity.
/// The external supervisor owns deadlines, screenshots, actual closure and process exit proof.</remarks>
internal static class NativeTextReachabilityProbe
{
    private static string directory = "";
    private static string phase = "startup";
    private static readonly string Caption = string.Join(" ", Enumerable.Repeat("Синтетический длинный раздел для проверки доступности текста.", 50)) + " ПОСЛЕДНЯЯ СТРОКА";
    private static readonly Assembly Views = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll"));

    [STAThread]
    private static int Main(string[] args)
    {
        directory = args[0];
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _ = app.Dispatcher.InvokeAsync(async () => app.Shutdown(await RunAsync()));
        return app.Run();
    }

    private static async Task<int> RunAsync()
    {
        FoundSearchViewModel? model = null;
        var owner = new Window { Title = "DocView MERGE-PRE-02 text fixture", Width = 400, Height = 100, Left = 80, Top = 650 };
        try
        {
            owner.Show();
            var adapter = new LegacySearchXmlAdapter();
            model = new FoundSearchViewModel(new FoundSearchService(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter), criteriaEditor: new SearchCriteriaXmlEditor(adapter));
            await model.LoadCriteriaAsync("<Options><Option name='Название' value='Тест'/></Options>");
            Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit = (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
            Func<Window, FoundSearchViewModel, Task<bool>> save = (_, _) => Task.FromResult(false);
            var search = View("SourceSearchWindow", model, model.CriteriaDocument!.Xml, edit, save, false, false);
            search.GetType().GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, [typeof(bool)], null)!.Invoke(search, [true]);
            await ShowAsync(search, owner);
            var list = Walk((DependencyObject)search.Content).OfType<ListBox>().Single(x => AutomationProperties.GetAutomationId(x) == "Found.Summary");
            var rowType = Views.GetType("DocView.Presentation.Wpf.SourceSearchWindow+SummaryRow", true)!;
            var option = new SearchEditorOption(0, "Название", new Dictionary<string, string> { ["value"] = "Тест" }, false);
            list.ItemsSource = new[] { Activator.CreateInstance(rowType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [option, Caption, true], null)! };
            search.UpdateLayout();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var row = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(0);
            var rowText = Walk(row).OfType<TextBlock>().Single(x => x.Text == Caption);
            await CheckAsync(search, Walk(list).OfType<ScrollViewer>().Single(), rowText, "summary-last-line");
            var prompt = View("SearchDecisionWindow", Caption, "<Options/>");
            await ShowAsync(prompt, owner);
            var promptText = Walk((DependencyObject)prompt.Content).OfType<TextBlock>().Single(x => x.Text == Caption);
            var promptScroll = Walk((DependencyObject)prompt.Content).OfType<ScrollViewer>().Single(x => ReferenceEquals(x.Content, promptText));
            await CheckAsync(prompt, promptScroll, promptText, "prompt-last-line");
            await model.DisposeAsync(); model = null;
            owner.Close();
            Json("probe-result.json", new { Success = true, Checks = new[] { "summary-last-line", "prompt-last-line" }, DatabaseWrites = 0, NativeDpiParityClaimed = false, KeyboardScrollClaimed = false });
            return 0;
        }
        catch (Exception error)
        {
            Json("probe-result.json", new { Success = false, Phase = phase, FailureType = error.GetType().Name });
            return 1;
        }
        finally
        {
            if (model is not null) await model.DisposeAsync();
            owner.Close();
        }
    }

    private static async Task ShowAsync(Window window, Window owner)
    {
        window.Owner = owner; window.SizeToContent = SizeToContent.Manual;
        window.Width = Math.Max(420, window.MinWidth); window.Height = Math.Max(300, window.MinHeight);
        window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = 80; window.Top = 80;
        window.Show(); window.Activate();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static async Task CheckAsync(Window window, ScrollViewer scroll, TextBlock text, string name)
    {
        phase = name;
        if (!window.IsVisible || new WindowInteropHelper(window).Handle == IntPtr.Zero || scroll.ScrollableHeight <= 0 || text.Text != Caption) throw new InvalidOperationException();
        scroll.ScrollToEnd();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        var viewport = Walk(scroll).OfType<ScrollContentPresenter>().First();
        var bounds = text.TransformToAncestor(viewport).TransformBounds(new Rect(text.RenderSize));
        bool atEnd = Math.Abs(scroll.VerticalOffset - scroll.ScrollableHeight) <= 1;
        bool lastLineVisible = bounds.Bottom > 0 && bounds.Bottom <= viewport.ActualHeight + 1;
        if (!atEnd || !lastLineVisible) throw new InvalidOperationException();
        Json(name + ".json", new { WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(), AtEnd = atEnd, LastLineVisible = lastLineVisible, scroll.VerticalOffset, scroll.ScrollableHeight, ViewportHeight = viewport.ActualHeight, TextBottom = bounds.Bottom, FullCaptionLength = text.Text.Length, Route = "programmatic scroll on actual native View" });
        File.WriteAllText(Path.Combine(directory, name + ".ready"), "ready");
        await Until(() => !window.IsVisible);
    }

    private static Window View(string name, params object?[] arguments) => (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf." + name, true)!, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) foreach (var child in Walk(VisualTreeHelper.GetChild(root, index))) yield return child;
    }
    private static async Task Until(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition()) { if (watch.Elapsed.TotalSeconds > 25) throw new TimeoutException(); await Task.Delay(25); }
    }
    private static void Json(string file, object value) => File.WriteAllText(Path.Combine(directory, file), JsonSerializer.Serialize(value));
}
