using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly Wpf = Assembly.Load("DocView.Presentation.Wpf");
    private static readonly List<string> Checks = [];
    private static object Field(object value, string name) => value.GetType().GetField(name, Instance)!.GetValue(value)!;
    private static void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); Checks.Add(name); }
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var item in Visuals(VisualTreeHelper.GetChild(root, i))) yield return item;
    }
    private static void Capture(FrameworkElement element, string path)
    {
        element.UpdateLayout(); var image = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(element); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); encoder.Save(file);
    }
    private static async Task Wait(Func<bool> condition)
    { for (int n = 0; n < 100; n++) { if (condition()) return; await Task.Delay(50); } throw new TimeoutException("Owned UI did not settle"); }
    [STAThread]
    private static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int result = 1;
        app.Startup += async (_, _) =>
        {
            Window? main = null, send = null;
            try
            {
                string settings = Path.Combine(root, "appsettings.json"); File.WriteAllText(settings, "{\"UserInterface\":{\"Variant\":\"Legacy\"}}");
                Wpf.GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme")!.GetMethod("Initialize", Static)!.Invoke(null, [settings]);
                var archive = new SimulatedArchiveReader();
                var work = new ArchiveViewModel(new(archive, NullLogger<ArchiveBrowser>.Instance));
                var catalog = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
                var browser = new CatalogBrowser(catalog, catalog, catalog, catalog, NullLogger<CatalogBrowser>.Instance);
                var ctor = Wpf.GetType("DocView.Presentation.Wpf.MainWindow")!.GetConstructors(Instance).Single();
                var parameters = ctor.GetParameters(); var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
                void Set(string name, object value) => values[Array.FindIndex(parameters, p => p.Name == name)] = value;
                Set("model", work); Set("demo", true); Set("logs", new Lifetime()); Set("logger", NullLogger.Instance); Set("catalog", new CatalogViewModel(browser));
                Set("lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, format, multiple) => new(browser, kind, text, format, multiple)));
                main = (Window)ctor.Invoke(values); main.Show();
                var grid = (DataGrid)Field(main, "documents"); await Wait(() => grid.Items.Count > 0 && grid.IsEnabled);
                await Task.Delay(200);
                var toolbar = Visuals(main).OfType<WrapPanel>().Single(panel => AutomationProperties.GetAutomationId(panel) == "Archive.MainToolbar");
                string[] ids = toolbar.Children.OfType<Button>().Select(AutomationProperties.GetAutomationId).ToArray();
                Check(ids.Contains("Toolbar.SavePart") && ids.Contains("Toolbar.SaveFragment") && ids.Contains("Menu.Print"), "LegacyToolbarMissingActionsRestored");
                Check(!ids.Contains("Archive.GotoWork") && !ids.Contains("Catalog.Goto") && !ids.Contains("Preview.Next"), "HiddenLegacyButtonsAndImageNavigationNotInMainBand");
                Check(toolbar.Children.OfType<Button>().All(button => button.Content is Image), "MainToolbarUsesIcons");
                var menu = Visuals(main).OfType<Menu>().Single(value => AutomationProperties.GetAutomationId(value) == "Archive.Menu");
                Check(menu.Items.OfType<MenuItem>().Where(value => value.Visibility == Visibility.Visible).Select(value => value.Header!.ToString()).SequenceEqual(
                    new[] { "Документ", "Вид", "Заметки", "Настройки", "Перейти…", "Отправить…", "Связать…", "?" }), "LegacyMainMenuRootComposition");
                var docMenu = menu.Items.OfType<MenuItem>().First();
                Check(!docMenu.Items.OfType<MenuItem>().Any(value => AutomationProperties.GetAutomationId(value).Contains("Recovery")), "NoRecoveryCommandsInLegacyDocumentMenu");
                var sendMenu = menu.Items.OfType<MenuItem>().Single(value => AutomationProperties.GetAutomationId(value) == "Menu.Send");
                Check(sendMenu.Items.OfType<MenuItem>().Select(AutomationProperties.GetAutomationId).SequenceEqual(
                    new[] { "Menu.Print", "Editor.Menu.PrintFragment", "Menu.PrintDocument", "Archive.SendMessage", "Menu.Email", "Menu.ArchiveImageOutput" }), "LegacySendMenuComposition");
                Check(sendMenu.Items.OfType<MenuItem>().Single(value => AutomationProperties.GetAutomationId(value) == "Menu.PrintDocument").Command is null,
                    "UnavailableDocumentPrintDoesNotInvokeImagePrint");
                var settingsMenu = menu.Items.OfType<MenuItem>().Single(value => AutomationProperties.GetAutomationId(value) == "Menu.Settings");
                Check(settingsMenu.Items.OfType<MenuItem>().Where(value => value.Visibility == Visibility.Visible).Select(AutomationProperties.GetAutomationId).SequenceEqual(
                    new[] { "Menu.MessageSettings", "Archive.MailingLists", "Menu.FaxSettings", "Messages.Placement", "Menu.LinkSettings", "Menu.Columns", "Menu.FolderSettings", "Menu.Interpolation", "Menu.DocumentLoadSettings", "Menu.AlwaysPrintSettings", "Menu.ScannerSettings" }), "LegacySettingsMenuOrder");
                Capture(main, Path.Combine(root, "main.png"));
                var scroll = Visuals(grid).OfType<ScrollViewer>().First(); int initial = grid.Items.Count;
                var bar = Visuals(grid).OfType<ScrollBar>().First(value => value.Orientation == Orientation.Vertical && value.IsVisible);
                var thumb = Visuals(bar).OfType<Track>().Single().Thumb;
                if (args.Contains("--native"))
                {
                    await DragScroll(main, grid, true); await Task.Delay(600); await Wait(() => grid.IsEnabled);
                    Check(grid.Items.Count > initial, "NativeThumbDownTriggersLazyAppend");
                    double nativeBottom = scroll.VerticalOffset;
                    await DragScroll(main, grid, false); await Task.Delay(300);
                    Check(scroll.VerticalOffset < nativeBottom, "NativeThumbReturnsUpAfterLazyAppend");
                }
                else
                {
                    thumb.RaiseEvent(new DragStartedEventArgs(0, 0)); scroll.ScrollToEnd(); await Task.Delay(300);
                    Check(grid.Items.Count == initial, "NoLazyAppendWhileScrollThumbHeld");
                    scroll.ScrollToTop(); await Task.Delay(150); thumb.RaiseEvent(new DragCompletedEventArgs(0, -100, false)); await Task.Delay(200);
                    Check(grid.Items.Count == initial && scroll.VerticalOffset < 1, "UpwardThumbReleaseDoesNotLoadMoreOrSnapBack");
                    thumb.RaiseEvent(new DragStartedEventArgs(0, 0)); scroll.ScrollToEnd(); await Task.Delay(200);
                    thumb.RaiseEvent(new DragCompletedEventArgs(0, 100, false)); await Wait(() => grid.Items.Count > initial);
                    Check(grid.Items.Count > initial, "DownwardThumbReleaseLoadsNextPage");
                }
                scroll.ScrollToEnd(); await Task.Delay(200); double bottom = scroll.VerticalOffset;
                scroll.ScrollToTop(); await Task.Delay(300); Check(bottom > 0 && scroll.VerticalOffset < bottom, "DocumentListReturnsUpAfterLazyAppend");
                // A selected/current bottom row must not pin viewport while the user scrolls independently.
                grid.SelectedItem = grid.Items[grid.Items.Count - 1]; grid.CurrentItem = grid.SelectedItem;
                grid.ScrollIntoView(grid.SelectedItem); await Task.Delay(200); scroll.ScrollToTop(); await Task.Delay(300);
                Check(scroll.VerticalOffset < 1, "SelectedBottomRowDoesNotPinViewport");
                var store = new SimulatedMessageSendStore(archive, archive);
                var mailing = new MailingListService(new SimulatedMailingListStore(), NullLogger<MailingListService>.Instance);
                var model = new MessageSendViewModel(new(1), [1001], new(store), new(store, new(archive, NullLogger<WorkBatchService>.Instance), NullLogger<MessageSendService>.Instance), mailing);
                send = (Window)Activator.CreateInstance(Wpf.GetType("DocView.Presentation.Wpf.MessageSendWindow")!, Instance, null, [model, (Func<MailingListViewModel>)(() => new(mailing))], null)!;
                send.Owner = main; send.Show(); await Wait(() => model.CanEdit && model.Recipients.Count > 0); await Task.Delay(100);
                Check(send.Width == 600 && send.MinWidth == send.MaxWidth, "F7LegacyFixedWidth");
                var common = (TextBox)Field(send, "common"); var sendButton = (Button)Field(send, "send");
                var recipients = (DataGrid)Field(send, "recipients");
                Check(sendButton.TranslatePoint(new Point(), send).Y < common.TranslatePoint(new Point(), send).Y, "F7CommandsAboveMessage");
                Check(common.ActualHeight == 48 && recipients.ActualWidth > 550, "F7CommonHeightAndFullWidthRecipients");
                Check(!((System.Windows.Controls.Primitives.Popup)Field(send, "employeePicker")).IsOpen, "F7DirectoryPickerInitiallyHidden");
                common.Text = "Локальный тест, без отправки";
                Check(model.CommonText == common.Text, "F7DraftBindingRetained");
                Capture(send, Path.Combine(root, "send-f7.png"));
                await (Task)send.GetType().GetMethod("CloseOwnedAsync", Instance)!.Invoke(send, null)!; send = null;
                Watermark(root);
                result = 0;
            }
            catch (Exception error) { File.WriteAllText(Path.Combine(root, "failure.txt"), error.ToString()); }
            finally
            {
                if (send is not null) await (Task)send.GetType().GetMethod("CloseOwnedAsync", Instance)!.Invoke(send, null)!;
                if (main is not null) main.GetType().GetMethod("RequestExit", Instance)!.Invoke(main, null);
                File.WriteAllText(Path.Combine(root, "result.json"), JsonSerializer.Serialize(new { Result = result, Checks, RealSql = false, RealDelivery = false }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(result);
            }
        };
        app.Run(); return result;
    }
    private static void Watermark(string root)
    {
        int width = 400, height = 600; var pixels = Enumerable.Repeat((byte)255, width * height * 4).ToArray();
        var frame = new PageFrame(2, width, height, pixels, 0) { IsAnnulled = true, StampView = new(new(width, height, 96, 96), new(1, 0, 0, 1, 0, 0), 0, 0) };
        var method = Wpf.GetType("DocView.Presentation.Wpf.EditorFrameImage")!.GetMethod("Create", Static)!;
        var image = (BitmapSource)method.Invoke(null, [frame])!;
        var copy = new byte[pixels.Length]; image.CopyPixels(copy, width * 4, 0);
        Check(copy.Where((value, index) => index % 4 == 0 && value < 100).Any(), "AnnulmentHasVisibleRedPixels");
        Check(pixels.All(value => value == 255), "AnnulmentNeverMutatesBasePixels");
        var thumbnail = (BitmapSource)method.Invoke(null, [frame with { Purpose = PageRenderPurpose.Thumbnail }])!;
        thumbnail.CopyPixels(copy, width * 4, 0); Check(copy.All(value => value == 255), "AnnulmentExcludedFromThumbnails");
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(Path.Combine(root, "annulled.png")); encoder.Save(file);
    }
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extra);
    private static async Task DragScroll(Window owner, DataGrid grid, bool down)
    {
        nint handle = new WindowInteropHelper(owner).Handle;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            owner.Activate(); uint foreground = GetWindowThreadProcessId(GetForegroundWindow(), out _), own = GetCurrentThreadId();
            bool attached = foreground != 0 && foreground != own && AttachThreadInput(own, foreground, true);
            try { SetForegroundWindow(handle); grid.Focus(); }
            finally { if (attached) AttachThreadInput(own, foreground, false); }
            await Task.Delay(100); if (GetForegroundWindow() == handle) break;
        }
        Check(GetForegroundWindow() == handle, "OwnedWindowForegroundForThumb");
        var bar = Visuals(grid).OfType<ScrollBar>().First(value => value.Orientation == Orientation.Vertical && value.IsVisible);
        var track = Visuals(bar).OfType<Track>().Single(); var thumb = track.Thumb;
        var start = thumb.PointToScreen(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2));
        double distance = down ? track.ActualHeight - thumb.ActualHeight : -(track.ActualHeight - thumb.ActualHeight);
        SetCursorPos((int)start.X, (int)start.Y); await Task.Delay(75); mouse_event(2, 0, 0, 0, 0);
        await Task.Delay(100);
        Checks.Add($"ThumbStart: point={start}, distance={distance}, dragging={thumb.IsDragging}, captured={Mouse.Captured?.GetType().Name}");
        try
        {
            for (int step = 1; step <= 20; step++) { SetCursorPos((int)start.X, (int)(start.Y + distance * step / 20)); await Task.Delay(30); }
        }
        finally { mouse_event(4, 0, 0, 0, 0); }
        await Task.Delay(150);
    }
    private sealed class Lifetime : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
