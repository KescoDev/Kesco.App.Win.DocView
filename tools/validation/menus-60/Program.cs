using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Infrastructure;
using DocView.Presentation.Core;

internal static class Program
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    private static readonly List<string> checks = [];
    private static void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
    private static object Field(object owner, string name) => owner.GetType().GetField(name, Any)!.GetValue(owner)!;
    private static void Open(DataGrid grid) => grid.RaiseEvent((ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs), Any, null, [grid, true], null)!);
    private static async Task Wait(Func<bool> ready) { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25)); while (!ready()) await Task.Delay(20, deadline.Token); }
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        string evidence = Path.GetFullPath(args[0]); Directory.CreateDirectory(evidence);
        string themePath = Path.Combine(evidence, "appsettings.json");
        var theme = args.Length > 1 ? Enum.Parse<InterfaceVariant>(args[1]) : InterfaceVariant.Legacy;
        InterfaceAppearanceSettings.Save(themePath, theme);
        Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme", true)!.GetMethod("Initialize", Any)!.Invoke(null, [themePath]);
        int exit = 1; string? failure = null;
        app.Startup += async (_, _) =>
        {
            Window? main = null;
            try
            {
                var fixture = Assembly.Load("UiProbe59").GetType("Program", true)!;
                main = (Window)fixture.GetMethod("CreateMain", Any)!.Invoke(null, null)!;
                main.Show(); await Wait(() => !(bool)Field(main, "initializingWorkspace"));
                var workspace = (ArchiveWorkspaceViewModel)Field(main, "workspace");
                var grid = (DataGrid)Field(main, "documents");
                Open(grid); Check(grid.ContextMenu.Items.Count == 0, "ZeroArchiveSelectionHasNoDocumentCommands");
                grid.SelectedItem = workspace.Documents[0]; await Wait(() => workspace.Details is not null && !workspace.IsBusy);
                var card = workspace.Details;
                Open(grid);
                MenuItem Item(string id) => grid.ContextMenu.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == id);
                var copy = Item("DocumentList60.CopyId"); copy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == workspace.Documents[0].DocumentId.ToString(), "ActualMainMenuCopiesCapturedCode");
                grid.Focus(); Keyboard.Focus(grid);
                bool handled = (bool)main.GetType().GetMethod("TryExecuteDocumentListShortcut60", Any)!.Invoke(main, [Key.C, ModifierKeys.Control])!;
                Check(handled && Clipboard.GetText() == workspace.Documents[0].DocumentId.ToString(), "KeyboardAdapterUsesSameCapturedCode");
                Item("DocumentList60.CopyName").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText().Contains(workspace.Documents[0].Title), "ActualMainMenuCopiesName");
                Check(ReferenceEquals(card, workspace.Details), "MenuOpeningDoesNotReloadCard");
                grid.ContextMenu.PlacementTarget = grid; grid.ContextMenu.IsOpen = true;
                await Task.Delay(100); grid.ContextMenu.UpdateLayout();
                Check(grid.ContextMenu.ActualWidth > 0 && grid.ContextMenu.ActualHeight > 0, "ActualPopupRendered:" + theme);
                var image = new RenderTargetBitmap((int)Math.Ceiling(grid.ContextMenu.ActualWidth), (int)Math.Ceiling(grid.ContextMenu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                image.Render(grid.ContextMenu); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
                using (var file = File.Create(Path.Combine(evidence, "menu.png"))) encoder.Save(file);
                grid.ContextMenu.IsOpen = false;
                string previous = Clipboard.GetText(); grid.SelectedItem = workspace.Documents[1];
                copy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == previous, "StaleMenuCannotCopyAnotherRow");
                await Wait(() => !workspace.IsBusy && workspace.Details is not null);
                grid.SelectedItems.Add(workspace.Documents[2]); await Wait(() => workspace.SelectedCount == 2);
                Open(grid);
                Check(!grid.ContextMenu.Items.OfType<MenuItem>().Any(item => AutomationProperties.GetAutomationId(item).Contains("CopyId")), "MultipleSelectionDoesNotAcquireSingleRowClipboard");
                Check(!grid.ContextMenu.Items.OfType<MenuItem>().Any(item => AutomationProperties.GetAutomationId(item).Contains("NativeImageDelete")), "MultipleSelectionDoesNotAcquireImageDelete");
                var wpf = Assembly.Load("DocView.Presentation.Wpf"); var builder = wpf.GetType("DocView.Presentation.Wpf.LegacyListMenuBuilder60", true)!;
                foreach (var kind in Enum.GetValues<LegacyListMenuKind60>())
                {
                    var menu = new ContextMenu();
                    Func<string, MenuItem?> resolve = key => key is "SavePart" or "PersonFolder" ? null : new MenuItem();
                    builder.GetMethod("Populate", Any)!.Invoke(null, [menu, new LegacyListMenuContext60(kind, 1, true, true), resolve]);
                    Check(menu.Items.Count == 0 || menu.Items[0] is not Separator && menu.Items[^1] is not Separator, "NoEdgeSeparators:" + kind);
                    Check(!menu.Items.Cast<object>().Zip(menu.Items.Cast<object>().Skip(1)).Any(pair => pair.First is Separator && pair.Second is Separator), "NoAdjacentSeparators:" + kind);
                }
                bool current = true; var command = new CounterCommand();
                var bound = (MenuItem)builder.GetMethod("Command", Any)!.Invoke(null, ["Test", command, new Func<bool>(() => current), null])!;
                bound.Command.Execute(null); current = false; bound.Command.Execute(null);
                Check(command.Executions == 1 && !bound.Command.CanExecute(null), "BorrowedCommandRejectsStaleTarget");
                var links = new ContextMenu();
                foreach (string id in new[] { "Links.OpenDocument", "Links.Delete", "Links.MoveUp", "Links.MoveDown" })
                {
                    var item = new MenuItem(); AutomationProperties.SetAutomationId(item, id); links.Items.Add(item);
                }
                bool linkCurrent = true;
                wpf.GetType("DocView.Presentation.Wpf.LinkedDocumentMenu60", true)!.GetMethod("Complete", Any)!.Invoke(null,
                    [links, 11507, "Synthetic linked document", new Func<bool>(() => linkCurrent)]);
                Check(links.Items.OfType<MenuItem>().Select(AutomationProperties.GetAutomationId).SequenceEqual(
                    new[] { "Links.MoveUp", "Links.MoveDown", "Links.Delete", "Links.CopyId", "Links.CopyName", "Links.OpenDocument" }), "LinkedMenuSourceOrder");
                var linkCopy = links.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == "Links.CopyId");
                linkCopy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == "11507", "LinkedMenuCopiesCapturedId");
                linkCurrent = false; Clipboard.SetText("unchanged"); linkCopy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == "unchanged", "LinkedMenuRejectsStaleTarget");
                exit = 0;
            }
            catch (Exception error) { failure = error.ToString(); Console.Error.WriteLine(failure); }
            finally
            {
                if (main is { IsVisible: true }) { main.GetType().GetMethod("RequestExit", Any)!.Invoke(main, null); await Wait(() => !main.IsVisible); }
                Directory.CreateDirectory(args[0]);
                File.WriteAllText(Path.Combine(args[0], "menu60.json"), JsonSerializer.Serialize(new { Passed = exit == 0, Theme = theme.ToString(), Failure = failure, Checks = checks, ActualWpf = true, SyntheticArchive = true, ProductionSql = false }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }
    private sealed class CounterCommand : ICommand
    {
        internal int Executions;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Executions++;
    }
}
