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
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

internal static class Program
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    private static readonly List<string> checks = [];
    private static void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
    private static object Field(object owner, string name) => owner.GetType().GetField(name, Any)!.GetValue(owner)!;
    private static void Open(DataGrid grid) => grid.RaiseEvent((ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs), Any, null, [grid, true], null)!);
    private static async Task Wait(Func<bool> ready) { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25)); while (!ready()) await Task.Delay(20, deadline.Token); }
    private static async Task CheckFrameworkClipboard(string[] args, string name)
    {
        if (args.Length < 3) return;
        string text = Clipboard.GetText(), html = Clipboard.GetData(DataFormats.Html) as string ?? "";
        string result = Path.Combine(Path.GetFullPath(args[0]), name + "-framework.txt");
        var start = new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(args[2])) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("read"); start.ArgumentList.Add(result);
        using var process = System.Diagnostics.Process.Start(start)!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await process.WaitForExitAsync(deadline.Token); }
        catch { if (!process.HasExited) process.Kill(); throw; }
        Check(process.ExitCode == 0, name + "FrameworkReaderExited");
        var lines = File.ReadAllLines(result);
        Check(lines.Contains("TextBase64=" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text))), name + "FrameworkTextMatches");
        Check(lines.Contains("HtmlBase64=" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(html))), name + "FrameworkHtmlMatches");
        Check(lines.Contains("FormatAdvertised=False"), name + "DoesNotAdvertiseUnusableLegacyObject");
    }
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
                await CheckFrameworkClipboard(args, "SingleCode");
                grid.Focus(); Keyboard.Focus(grid);
                bool handled = (bool)main.GetType().GetMethod("TryExecuteDocumentListShortcut60", Any)!.Invoke(main, [Key.C, ModifierKeys.Control])!;
                Check(handled && Clipboard.GetText() == workspace.Documents[0].DocumentId.ToString(), "KeyboardAdapterUsesSameCapturedCode");
                Item("DocumentList60.CopyName").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText().Contains(workspace.Documents[0].Title), "ActualMainMenuCopiesName");
                await CheckFrameworkClipboard(args, "DocumentName");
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
                grid.SelectedItem = workspace.Documents[0]; await Wait(() => !workspace.IsBusy);
                Clipboard.SetText("selection-return"); copy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == "selection-return", "SelectionReturnDoesNotReviveOldMenu");
                grid.SelectedItem = workspace.Documents[1]; await Wait(() => !workspace.IsBusy);
                grid.SelectedItems.Add(workspace.Documents[2]); await Wait(() => workspace.SelectedCount == 2);
                Open(grid);
                Check(!grid.ContextMenu.Items.OfType<MenuItem>().Any(item => AutomationProperties.GetAutomationId(item).Contains("CopyId")), "MultipleSelectionDoesNotAcquireSingleRowClipboard");
                grid.Focus(); Keyboard.Focus(grid);
                main.GetType().GetMethod("TryExecuteDocumentListShortcut60", Any)!.Invoke(main, [Key.C, ModifierKeys.Control]);
                Check(Clipboard.GetText() == DocumentClipboard60.Codes(grid.SelectedItems.Cast<ArchiveDocumentRow>().Select(row => row.DocumentId).ToArray()), "MultipleSelectionCopiesAllCodes");
                await CheckFrameworkClipboard(args, "MultipleCodes");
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
                    [links, 11507, "Synthetic linked document", new Func<bool>(() => linkCurrent), null, null, null]);
                Check(links.Items.OfType<MenuItem>().Select(AutomationProperties.GetAutomationId).SequenceEqual(
                    new[] { "Links.MoveUp", "Links.MoveDown", "Links.Delete", "Links.CopyId", "Links.CopyName", "Links.OpenDocument" }), "LinkedMenuSourceOrder");
                var linkCopy = links.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == "Links.CopyId");
                linkCopy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == "11507", "LinkedMenuCopiesCapturedId");
                linkCurrent = false; Clipboard.SetText("unchanged"); linkCopy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == "unchanged", "LinkedMenuRejectsStaleTarget");
                linkCurrent = true;
                int opened = 0;
                var targets = new List<(string Caption, Func<bool> IsAvailable, Func<Task> OpenAsync)>
                    { ("Existing window", () => true, () => { opened++; return Task.CompletedTask; }) };
                wpf.GetType("DocView.Presentation.Wpf.LinkedDocumentMenu60", true)!.GetMethod("Complete", Any)!.Invoke(null,
                    [links, 11507, "Письмо & ответ", new Func<bool>(() => linkCurrent), "https://example.test/doc?docid=11507", targets, new Action<Exception>(error => throw error)]);
                links.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == "Links.CopyLink").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Clipboard.GetText() == "https://example.test/doc?docid=11507" && Clipboard.ContainsData(DataFormats.Html), "LinkedCopiesPlainAndHtmlHttpLink");
                await CheckFrameworkClipboard(args, "HttpLink");
                var destination = (MenuItem)links.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == "Links.OpenDocument").Items[0];
                destination.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                linkCurrent = false; destination.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(opened == 1, "ExistingWindowCallbackRejectsStaleLinkMenu");
                var candidates = new DataGrid { ContextMenu = new ContextMenu(), SelectionMode = DataGridSelectionMode.Single };
                candidates.Items.Add(1); candidates.Items.Add(2); candidates.SelectedIndex = 0;
                int shown = 0, rights = 0;
                wpf.GetType("DocView.Presentation.Wpf.CandidateDocumentMenu60", true)!.GetMethod("Install", Any)!.Invoke(null,
                    [candidates, new Func<object?, int?>(row => row as int?), new Func<int, bool>(id => id == 1),
                    new Func<int, Task>(id => { shown++; return Task.CompletedTask; }), new Func<int, Task>(id => { rights++; return Task.CompletedTask; }),
                    new Func<bool>(() => true), new Action<Exception>(error => throw error)]);
                Open(candidates);
                Check(candidates.ContextMenu.Items.Count == 2, "AuthorizedCandidateShowsShowAndRights");
                var oldRights = (MenuItem)candidates.ContextMenu.Items[1];
                ((MenuItem)candidates.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                candidates.SelectedIndex = 1; oldRights.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Open(candidates);
                Check(candidates.ContextMenu.Items.Count == 1 && AutomationProperties.GetAutomationId((MenuItem)candidates.ContextMenu.Items[0]) == "Candidate60.Rights", "UnauthorizedCandidateHasRightsOnly");
                ((MenuItem)candidates.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(shown == 1 && rights == 1, "CandidateCallbacksRejectStaleSelection");
                grid.SelectedItems.Clear(); grid.SelectedItem = workspace.Documents[0];
                await Wait(() => !workspace.IsBusy && workspace.Details is not null);
                var formReader = new MenuFormReader();
                var shell = (ArchiveShellViewModel)Field(main, "shell");
                if (!shell.Commands.ContainsKey("Menu.AddForm")) shell.Register("Menu.AddForm", () => Task.CompletedTask);
                main.GetType().GetMethod("ConfigureTypedFormMenus60", Any)!.Invoke(main,
                    [new TypedElectronicFormService60(formReader, new TypedElectronicFormAddress60())]);
                var admission = (TypedFormMenuAdmission60)Field(main, "typedFormAdmission60");
                await Wait(() => admission.Snapshot is not null);
                Open(grid);
                var children = Item("DocumentList60.ChildForm");
                Check(children.IsEnabled && children.Items.Count == 1 && Item("DocumentList60.AnswerForm").IsEnabled,
                    "TypedChildAndAnswerUseAdmittedMetadata");
                Check(!Item("DocumentList60.AddForm").IsEnabled, "ExistingElectronicDataDisablesAddForm");
                var oldChild = (MenuItem)children.Items[0];
                grid.SelectedItem = workspace.Documents[1]; await Wait(() => !workspace.IsBusy && admission.Snapshot?.DocumentId == workspace.Documents[1].DocumentId);
                int beforeStale = formReader.Reads;
                oldChild.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Task.Delay(30);
                Check(formReader.Reads == beforeStale, "StaleTypedFormDoesNotRecheckOrLaunch");
                await (Task)main.GetType().GetMethod("DisposeTypedFormMenus60Async", Any)!.Invoke(main, null)!;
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
    private sealed class MenuFormReader : ITypedElectronicFormMenuReader60
    {
        internal int Reads;
        public Task<TypedElectronicFormMenu60?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        {
            Reads++;
            return Task.FromResult<TypedElectronicFormMenu60?>(new(documentId, 3, false,
                [new(8, 42, "Child (field 42)", "https://example.test/child")], new(9, null, "Answer", "https://example.test/answer")));
        }
        public Task<bool> HasExistingChildAsync(DocumentReadContext context, int documentId, TypedElectronicFormTarget60 target, CancellationToken token)
            => Task.FromResult(false);
    }
}
