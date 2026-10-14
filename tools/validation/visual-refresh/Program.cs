using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly Wpf = Assembly.Load("DocView.Presentation.Wpf");
    private static object Field(object target, string name) => target.GetType().GetField(name, Instance)!.GetValue(target)!;
    private static readonly List<string> checks = [];
    private static void Check(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); checks.Add(name); }

    [STAThread]
    private static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        string mode = args.Length > 1 ? args[1] : "light";
        bool interactive = args.Contains("--preview");
        Environment.SetEnvironmentVariable("DOCVIEW_VISUAL_THEME", null);
        string settingsPath = Path.Combine(output, "appsettings-" + mode + ".json");
        File.WriteAllText(settingsPath, "{\"Unrelated\":42,\"UserInterface\":{\"Variant\":\"" + mode + "\"}}");
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, error) =>
        { File.WriteAllText(Path.Combine(output, "dispatcher-failure-" + mode + ".txt"), error.Exception.ToString()); error.Handled = true; app.Shutdown(3); };
        var appearance = Wpf.GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme", true)!;
        appearance.GetMethod("Initialize", Static)!.Invoke(null, [settingsPath]);
        int result = 1;
        var watchdog = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        watchdog.Tick += (_, _) => { Console.Error.WriteLine("Probe deadline"); app.Shutdown(2); }; watchdog.Start();
        app.Startup += async (_, _) =>
        {
            Window? main = null, lookup = null; IDisposable? wait = null;
            try
            {
                var waitType = Wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor", true)!;
                wait = (IDisposable)Activator.CreateInstance(waitType, Instance, null, [app.Dispatcher], null)!;
                // Reuse only the existing synthetic factory; do not run its regression suite or production composition.
                var factory = Assembly.Load("UiProbe59").GetType("Program", true)!;
                main = (Window)factory.GetMethod("CreateMain", Static)!.Invoke(null, null)!;
                main.WindowState = WindowState.Normal; main.Width = 1280; main.Height = 800;
                main.WindowStartupLocation = WindowStartupLocation.Manual; main.Left = -20000; main.Top = 0;
                main.ShowInTaskbar = false; main.ShowActivated = false; main.Show();
                await Until(() => !(bool)Field(main, "initializingWorkspace"));
                var workspace = (ArchiveWorkspaceViewModel)Field(main, "workspace");
                var grid = (DataGrid)Field(main, "documents");
                var preview = ((ArchiveViewModel)Field(main, "model")).Preview!;
                grid.SelectedItem = workspace.Documents[0];
                await Until(() => preview.Frame is not null); await Task.Delay(200); main.UpdateLayout();
                Check(grid.EnableRowVirtualization && grid.EnableColumnVirtualization, "MainGridVirtualization");
                Check(workspace.SelectedCount == 1, "MainSelectionPreserved");
                var surface = Field(main, "contentSurface");
                var band = (Panel)Field(surface, "toolbar");
                Check(band.ActualHeight > 0, "PreviewCommandBandPresent");
                var next = band.Children.OfType<Button>().First(x => AutomationProperties.GetAutomationId(x) == "Preview.Next");
                Check(next.Command?.CanExecute(null) == true, "PageNavigationEnabled");
                next.Command!.Execute(null); await Until(() => preview.PageNumber == "2");
                await Task.Delay(150);
                Check(Equals(grid.SelectedItem, workspace.Documents[0]), "PageNavigationPreservesDocumentSelection");
                var split = (Grid)Field(main, "legacyBody");
                Check(split.ColumnDefinitions.Count == 5 && split.ColumnDefinitions[1].Width.Value == 8, "MainTracksPreserved");
                // The shared regression factory renders nearly transparent test pixels. For the visual sample only,
                // display a clearly labelled synthetic sheet after verifying its real navigation pipeline.
                ((Image)Field(surface, "page")).Source = SamplePage();
                Capture(main, Path.Combine(output, "main-" + mode + ".png"));

                using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>
                { [LookupKind.Person] = [new(1, "Тестовая организация Альфа"), new(2, "Тестовая организация Бета"), new(3, "Длинное название организации для проверки читаемости и обрезания текста")] }, new CatalogPreferences(1));
                var browser = new CatalogBrowser(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
                var model = new LookupViewModel(browser, LookupKind.Person, "", LookupValueFormat.Ids, true);
                lookup = (Window)Activator.CreateInstance(Wpf.GetType("DocView.Presentation.Wpf.LookupWindow", true)!, Instance, null, [model], null)!;
                lookup.WindowStartupLocation = WindowStartupLocation.Manual; lookup.Left = -20000; lookup.Top = 0;
                lookup.ShowActivated = false; lookup.ShowInTaskbar = false; lookup.Show();
                await Until(() => model.Items.Count == 3 && !model.IsBusy);
                var available = (DataGrid)Field(lookup, "available"); var expected = model.Items[0]; available.SelectedItem = expected;
                var choose = (Button)Field(lookup, "choose"); choose.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(() => model.Selected.Count == 1); lookup.UpdateLayout(); await Task.Delay(100);
                Capture(lookup, Path.Combine(output, "lookup-" + mode + ".png"));
                Check(available.EnableRowVirtualization && model.Selected[0].Id == expected.Id, "LookupSelectionAndVirtualization");
                var search = (TextBox)Field(lookup, "search");
                Check(search.MaxLength == 300 && lookup.Width == 720 && lookup.Height == 620, "LookupGeometryAndInputContract");
                var themeType = Wpf.GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme", true)!;
                var enabled = (DependencyProperty)themeType.GetField("EnabledProperty", Static)!.GetValue(null)!;
                var dark = (DependencyProperty)themeType.GetField("DarkProperty", Static)!.GetValue(null)!;
                Check((bool)main.GetValue(enabled) == (mode != "legacy") && (bool)lookup.GetValue(enabled) == (mode != "legacy"), "BothWindowsUseRequestedMode");
                if (mode != "legacy") Check((bool)main.GetValue(dark) == (mode == "dark"), "RequestedPalette");
                var additional = new Window { Width = 350, Height = 200, Left = -20000, Top = 0, ShowInTaskbar = false, ShowActivated = false, Content = new Button { Content = "Дополнительное окно" } };
                additional.Show(); additional.UpdateLayout();
                CheckWindowCorners(lookup, mode);
                CheckWindowCorners(additional, mode);
                Check((bool)additional.GetValue(enabled) == (mode != "legacy"), "AdditionalWindowUsesTheme");
#pragma warning disable WPF0001
                Check((app.ThemeMode == ThemeMode.None) == (mode == "legacy"), "ApplicationThemeMatchesSetting");
#pragma warning restore WPF0001
                var icon = Descendants(main).OfType<Image>().First(x => AutomationProperties.GetAutomationId(x) == "Icon.Archive.SearchFound");
                Check((icon.Source is DrawingImage) == (mode != "legacy"), "ScopedVectorIcons");
                if (!interactive) await CheckCompactDialogs(output, mode);
                if (!interactive) await CheckSettings(main, lookup, additional, grid, settingsPath, output, appearance, enabled, dark);
                additional.Close();
                File.WriteAllText(Path.Combine(output, "result-" + mode + ".json"), JsonSerializer.Serialize(new
                { Passed = true, Mode = mode, Checks = checks, SyntheticData = true, Sql = false, Dpi = VisualTreeHelper.GetDpi(main).DpiScaleX,
                    Width = main.ActualWidth, Height = main.ActualHeight, ToolbarHeight = band.ActualHeight }, new JsonSerializerOptions { WriteIndented = true }));
                result = 0;
                if (interactive)
                {
                    watchdog.Stop();
                    main.Left = 30; main.Top = 30; main.ShowInTaskbar = true; main.ShowActivated = true;
                    lookup.Owner = main; lookup.Left = 400; lookup.Top = 110; lookup.ShowInTaskbar = true;
                    main.Activate(); lookup.Activate();
                    var closed = new TaskCompletionSource(); lookup.Closed += (_, _) => closed.TrySetResult();
                    await closed.Task;
                }
                else { lookup.Close(); await Until(() => !lookup.IsVisible); }
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); File.WriteAllText(Path.Combine(output, "failure-" + mode + ".txt"), ex.ToString()); }
            finally
            {
                if (lookup is { IsVisible: true }) lookup.Close();
                if (main is { IsVisible: true }) { main.GetType().GetMethod("RequestExit", Instance)!.Invoke(main, null); await Until(() => !main.IsVisible); }
                var factory = Assembly.Load("UiProbe59").GetType("Program", true)!;
                if (factory.GetField("stampSessions", Static)!.GetValue(null) is IAsyncDisposable sessions) await sessions.DisposeAsync();
                wait?.Dispose(); watchdog.Stop(); app.Shutdown(result);
            }
        };
        app.Run(); return result;
    }
    private static async Task CheckSettings(Window main, Window lookup, Window additional, DataGrid grid, string settingsPath,
        string output, Type appearance, DependencyProperty enabled, DependencyProperty dark)
    {
        Window OpenSettings()
        {
            var type = Wpf.GetType("DocView.Presentation.Wpf.WorkflowSettingsWindow", true)!;
            var window = (Window)type.GetConstructors(Instance).Single().Invoke([null, null]);
            window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = -20000; window.Top = 0;
            window.ShowInTaskbar = false; window.ShowActivated = false; window.Show(); window.UpdateLayout(); return window;
        }
        InterfaceVariant Current() => (InterfaceVariant)appearance.GetProperty("Current", Static)!.GetValue(null)!;
        InterfaceVariant Configured() => (InterfaceVariant)appearance.GetProperty("Configured", Static)!.GetValue(null)!;
        var running = Current();
        main.GetType().GetMethod("AttachWorkflowPreferences", Instance)!.Invoke(main, null);
        var settingsMenu = Descendants(main).OfType<MenuItem>().FirstOrDefault(x => AutomationProperties.GetAutomationId(x) == "Menu.Settings");
        Check(settingsMenu is not null && settingsMenu.Items.OfType<MenuItem>().Any(x => AutomationProperties.GetAutomationId(x) == "Menu.WorkflowSettings" && x.IsEnabled), "AdditionalSettingsAvailableWithoutOperatorDatabase");
        object selected = grid.SelectedItem;
        var text = (TextBox)Field(lookup, "search"); text.Text = "Несохранённый текст";
        var order = Current() == InterfaceVariant.Dark ? new[] { InterfaceVariant.Light, InterfaceVariant.Dark, InterfaceVariant.Legacy } :
            new[] { InterfaceVariant.Dark, InterfaceVariant.Light, InterfaceVariant.Legacy };
        foreach (var target in order)
        {
            var settings = OpenSettings();
            Check((bool)settings.GetValue(enabled) == (Current() != InterfaceVariant.Legacy), "SettingsInheritsCurrentTheme-" + target);
            await Task.Delay(120);
            CheckWindowCorners(settings, running.ToString().ToLowerInvariant());
            if (target == order[0]) Capture(settings, Path.Combine(output, "settings-" + Current().ToString().ToLowerInvariant() + ".png"));
            var choice = (ComboBox)Field(settings, "interfaceVariant");
            Check(choice.Items.Count == 3 && choice.IsEnabled, "ThreeLocalChoices-" + target);
            Check(Equals(choice.SelectedItem, Configured()), "ReopenedSettingsShowSavedChoice-" + target);
            choice.SelectedItem = target;
            var apply = (Button)Field(settings, "apply"); Check(apply.IsEnabled, "LocalApplyWithoutSql-" + target);
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Until(() => !settings.IsVisible);
            Check(InterfaceAppearanceSettings.Load(settingsPath) == target && Configured() == target, "PersistedForNextLaunch-" + target);
            Check(Current() == running && (bool)main.GetValue(enabled) == (running != InterfaceVariant.Legacy) && (bool)additional.GetValue(dark) == (running == InterfaceVariant.Dark), "RunningWindowsRetained-" + target);
            Check(ReferenceEquals(selected, grid.SelectedItem) && text.Text == "Несохранённый текст", "SelectionAndDraftPreserved-" + target);
            Check(System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(settingsPath))!["Unrelated"]!.GetValue<int>() == 42, "OtherJsonPreserved-" + target);
        }
        var cancel = OpenSettings(); var draft = (ComboBox)Field(cancel, "interfaceVariant"); draft.SelectedItem = InterfaceVariant.Dark;
        ((Button)Field(cancel, "cancel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Until(() => !cancel.IsVisible);
        Check(Current() == running && InterfaceAppearanceSettings.Load(settingsPath) == InterfaceVariant.Legacy, "CancelDoesNotChangeAppearance");
        var defaults = OpenSettings(); ((ComboBox)Field(defaults, "interfaceVariant")).SelectedItem = InterfaceVariant.Dark;
        ((Button)Field(defaults, "defaults")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check((InterfaceVariant)((ComboBox)Field(defaults, "interfaceVariant")).SelectedItem == InterfaceVariant.Legacy, "DefaultsSelectLegacy"); defaults.Close();
        var failure = OpenSettings(); ((ComboBox)Field(failure, "interfaceVariant")).SelectedItem = InterfaceVariant.Dark;
        using (var locked = new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ((Button)Field(failure, "apply")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => ((TextBlock)Field(failure, "status")).Text.Contains("appsettings.json", StringComparison.Ordinal));
            Check(failure.IsVisible && Current() == running && Configured() == InterfaceVariant.Legacy, "WriteFailureKeepsWindowAndPreviousTheme");
        }
        failure.Close();
        Check(main.FontFamily.Source == (running == InterfaceVariant.Legacy ? "Microsoft Sans Serif" : "Segoe UI") && main.FontSize == (running == InterfaceVariant.Legacy ? 11 : 12), "RunningTypographyRetained");
    }
    private static async Task Until(Func<bool> ready)
    { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)); while (!ready()) await Task.Delay(25, deadline.Token); }
    private static async Task CheckCompactDialogs(string output, string mode)
    {
        foreach (var (type, name, suffix) in new[] { ("SearchTextWindow", "Название", "text"),
            ("SearchTextWindow", "СтрокаПоиска", "free-text"), ("SearchChoiceWindow", "Image.ТипФайлаИзображения", "format"),
            ("SearchNumberWindow", "Номер", "number"), ("SearchIntervalWindow", "Дата", "date") })
        {
            var option = new SearchEditorOption(0, name, new Dictionary<string, string> { ["value"] = suffix == "format" ? "3" : "Договор 5534" }, false);
            object[] parameters = suffix == "date" ? [option, new DateTime(2026, 10, 13)] : [option];
            var window = (Window)Activator.CreateInstance(Wpf.GetType("DocView.Presentation.Wpf." + type, true)!, Instance, null, parameters, null)!;
            window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = -20000; window.Top = 0;
            window.ShowInTaskbar = false; window.ShowActivated = false; window.Show(); await Task.Delay(120); window.UpdateLayout();
            CheckWindowCorners(window, mode);
            if (suffix is "text" or "free-text" or "number")
            {
                var input = Descendants(window).OfType<TextBox>().Single();
                Check(input.Text == "Договор 5534" && input.ActualHeight == 20, "CompactInputRetained-" + suffix);
            }
            if (suffix == "format")
            {
                var choices = Descendants(window).OfType<CheckBox>().ToArray();
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(choices[0])!;
                ((System.Windows.Automation.Provider.IToggleProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)).Toggle();
                Check(choices[0].IsChecked == false && choices[1].IsChecked == true, "ThemedCheckboxAutomationAndConstraint");
            }
            if (suffix == "date")
            {
                var radio = Descendants(window).OfType<RadioButton>().First();
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(radio)!;
                ((System.Windows.Automation.Provider.ISelectionItemProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.SelectionItem)).Select();
                var date = Descendants(window).OfType<DatePicker>().First();
                Check(date.IsEnabled && date.ActualHeight == 23, "ThemedRadioAndCompactDatePicker");
                date.SelectedDate = new DateTime(2026, 10, 13); date.IsDropDownOpen = true; await Task.Delay(80);
                Check(date.IsDropDownOpen, "DatePickerPopupOpens"); date.IsDropDownOpen = false;
            }
            Capture(window, Path.Combine(output, "search-" + suffix + "-" + mode + ".png"));
            window.Close();
        }
        var commands = (System.Collections.IDictionary)Wpf.GetType("DocView.Presentation.Wpf.CommandIcons", true)!.GetField("Commands", Static)!.GetValue(null)!;
        var glyph = Wpf.GetType("DocView.Presentation.Wpf.ExperimentalIcons", true)!.GetMethod("Glyph", Static)!;
        Check(commands.Keys.Cast<string>().All(key => glyph.Invoke(null, [key]) is string), "AllPackagedCommandsHaveModernGlyphs");
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var next in Descendants(child)) yield return next; }
    }
    private static void CheckWindowCorners(Window window, string mode)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        int result = DwmGetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 33, out int preference, sizeof(int));
        Check(result == 0 && (mode == "legacy" ? preference != 3 : preference == 3), "NativeChildCorners-" + window.GetType().Name);
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    private static void Capture(Window window, string path)
    {
        window.UpdateLayout(); var client = (FrameworkElement)window.Content;
        double width = client.ActualWidth + client.Margin.Left + client.Margin.Right;
        double height = client.ActualHeight + client.Margin.Top + client.Margin.Bottom;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height), 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
        bitmap.Render(backdrop); bitmap.Render(client); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
    private static DrawingImage SamplePage()
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawRectangle(Brushes.White, new Pen(Brushes.LightGray, 1), new Rect(0, 0, 560, 720));
            void Text(string text, double size, double x, double y, Brush brush) => context.DrawText(
                new FormattedText(text, System.Globalization.CultureInfo.GetCultureInfo("ru-RU"), FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), size, brush, 1), new Point(x, y));
            Text("DOCVIEW", 14, 44, 36, Brushes.SteelBlue);
            Text("Образец документа", 26, 44, 76, Brushes.Black);
            Text("Тестовые данные • визуальный эксперимент", 12, 44, 118, Brushes.Gray);
            context.DrawLine(new Pen(Brushes.LightGray, 1), new Point(44, 154), new Point(516, 154));
            Text("Расположение панелей и команд сохранено.", 14, 44, 182, Brushes.Black);
            Text("Оформление страницы не зависит от темы приложения.", 14, 44, 210, Brushes.Black);
            for (int row = 0; row < 6; row++)
            {
                double y = 272 + row * 42;
                context.DrawRectangle(row % 2 == 0 ? Brushes.WhiteSmoke : Brushes.White, null, new Rect(44, y, 472, 42));
                Text(row == 0 ? "№     Наименование" : $"{row}      Пример строки документа", 13, 54, y + 10, Brushes.DimGray);
            }
            Text("Демонстрационный лист. Не содержит рабочих данных.", 11, 44, 662, Brushes.Gray);
        }
        var image = new DrawingImage(drawing); image.Freeze(); return image;
    }
}
