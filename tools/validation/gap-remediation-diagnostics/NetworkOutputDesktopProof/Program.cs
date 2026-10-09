using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private static readonly List<string> checks = [];
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.DispatcherUnhandledException += (_, error) =>
        {
            error.Handled = true;
            File.WriteAllText(Path.Combine(args[0], "unhandled.json"), JsonSerializer.Serialize(new { Type = error.Exception.GetType().FullName, Stack = new System.Diagnostics.StackTrace(error.Exception, false).ToString() }));
            app.Shutdown(1);
        };
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(args[0]); exit = 0; }
            catch (Exception error) { failure = error.GetType().Name; Console.Error.WriteLine(error is InvalidOperationException ? error.Message : failure); File.WriteAllText(Path.Combine(args[0], "failure-stack.txt"), new System.Diagnostics.StackTrace(error, false).ToString()); }
            finally
            {
                try { foreach (Window window in app.Windows.Cast<Window>().ToArray()) await Close(window); }
                catch (Exception error) { exit = 1; failure = error.GetType().Name; File.WriteAllText(Path.Combine(args[0], "cleanup-failure-stack.txt"), new System.Diagnostics.StackTrace(error, false).ToString()); }
                finally
                {
                    File.WriteAllText(Path.Combine(args[0], "network-output-desktop.json"), JsonSerializer.Serialize(new { Success = exit == 0, Checks = checks, FailureType = failure, ActualSqlWrites = 0, PhysicalSmbInSeparateProbe = true }, new JsonSerializerOptions { WriteIndented = true }));
                    app.Shutdown(exit);
                }
            }
        };
        app.Run(); return exit;
    }
    private static async Task RunAsync(string evidence)
    {
        var port = new Fixture(); var model = Model(port); var window = Open(model);
        await WaitAsync(() => model.Items.Count == 1 && model.CanEdit);
        Require(new WindowInteropHelper(window).Handle != 0, "ActualArchiveOutputHwnd");
        var directory = Find<TextBox>(window, "ArchiveOutput.Directory"); var reason = Find<TextBox>(window, "ArchiveOutput.Reason");
        var network = Find<CheckBox>(window, "ArchiveOutput.ConfirmedNetwork"); var local = Find<CheckBox>(window, "ArchiveOutput.ConfirmedLocal");
        var save = Find<Button>(window, "ArchiveOutput.Save");
        Require(!save.IsEnabled, "EmptyDestinationCannotSave");
        directory.Text = @"\\synthetic\approved"; reason.Text = "synthetic fixture reason"; local.IsChecked = true;
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Require(!save.IsEnabled && model.ConfirmedLocal && !model.ConfirmedNetwork, "ActualLocalCheckboxDoesNotApproveUnc");
        network.IsChecked = true; await Dispatcher.Yield(DispatcherPriority.DataBind);
        Require(save.IsEnabled && model.ConfirmedNetwork, "ActualNetworkCheckboxApprovesUnc");
        directory.Text = @"\\synthetic\changed"; await Dispatcher.Yield(DispatcherPriority.DataBind);
        Require(!save.IsEnabled && network.IsChecked == false && local.IsChecked == false, "ActualDestinationEditClearsBothCheckboxes");
        network.IsChecked = true; await Dispatcher.Yield(DispatcherPriority.DataBind);
        await Screenshot(window, Path.Combine(evidence, "network-ready.png"));
        await ((AsyncUiCommand)save.Command).ExecuteAsync(); await Dispatcher.Yield(DispatcherPriority.DataBind);
        Require(port.Submits == 1 && port.Input is { ConfirmedNetwork: true, ConfirmedLocal: false }, "ActualCommandCapturesIndependentNetworkApproval");
        Require(!save.IsEnabled && model.Receipts.Single().Contains("Unknown", StringComparison.Ordinal), "UnknownVisibleAndCannotReplay");
        await ((AsyncUiCommand)Find<Button>(window, "ArchiveOutput.Recover").Command).ExecuteAsync();
        Require(port.Submits == 1 && port.Recoveries == 1, "ActualRecoveryDoesNotRepublish");
        await Close(window);
        Require(!window.IsVisible && port.Disposed, "ActualWindowClosesAndDisposesOwner");
        var held = new Fixture { Hold = true }; var heldModel = Model(held); var heldWindow = Open(heldModel);
        await WaitAsync(() => heldModel.Items.Count == 1 && heldModel.CanEdit);
        Find<TextBox>(heldWindow, "ArchiveOutput.Directory").Text = @"\\synthetic\approved";
        Find<TextBox>(heldWindow, "ArchiveOutput.Reason").Text = "synthetic fixture reason";
        Find<CheckBox>(heldWindow, "ArchiveOutput.ConfirmedNetwork").IsChecked = true;
        var pending = ((AsyncUiCommand)Find<Button>(heldWindow, "ArchiveOutput.Save").Command).ExecuteAsync(); await held.Entered.Task;
        await Dispatcher.Yield(DispatcherPriority.DataBind);
        Require(!Find<TextBox>(heldWindow, "ArchiveOutput.Directory").IsEnabled && !Find<Button>(heldWindow, "ArchiveOutput.Save").IsEnabled, "BusyActualInputsDisabled");
        await Close(heldWindow); await pending;
        Require(held.Cancelled && held.Disposed && !heldWindow.IsVisible, "ActualCloseCancelsAndJoinsOwnedSubmission");
        Require(System.Windows.Application.Current.Windows.Count == 0, "AllActualWindowsClosed");
    }
    private static ArchiveImageDiskOutputViewModel Model(Fixture port) => new(port, new DocumentNodeContext(71), [71], null, NullLogger.Instance);
    private static Task Close(Window window) => ((Task)window.GetType().GetMethod("CloseOwnedAsync", BindingFlags.Instance | BindingFlags.Public)!.Invoke(window, null)!).WaitAsync(TimeSpan.FromSeconds(10));
    private static Window Open(ArchiveImageDiskOutputViewModel model)
    {
        var type = Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.ArchiveImageOutputWindow", true)!;
        var window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, [model, NullLogger.Instance], null)!; window.Show(); return window;
    }
    private static T Find<T>(DependencyObject parent, string id) where T : FrameworkElement
    {
        T? Search(DependencyObject root)
        { if (root is T element && AutomationProperties.GetAutomationId(element) == id) return element; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var found = Search(VisualTreeHelper.GetChild(root, i)); if (found is not null) return found; } return null; }
        return Search(parent) ?? throw new InvalidOperationException("MissingActualControl");
    }
    private static async Task WaitAsync(Func<bool> ready)
    { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)); while (!ready()) { timeout.Token.ThrowIfCancellationRequested(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); } }
    private static async Task Screenshot(Window window, string path)
    { await Dispatcher.Yield(DispatcherPriority.Render); var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(path); encoder.Save(file); }
    private static void Require(bool value, string check) { if (!value) throw new InvalidOperationException(check); checks.Add(check); }
    private sealed class Fixture : IArchiveImageDiskOutput
    {
        internal bool Hold, Cancelled, Disposed; internal int Submits, Recoveries; internal ArchiveDiskOutputInput? Input;
        internal TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadChoicesAsync(DocumentReadContext origin, ImmutableArray<int> documentIds, CancellationToken token)
        {
            DateTime time = new(2026, 10, 9); var image = new DocumentImageMetadata(11, 71, time, 1, time, 1, 0, time, 1, "PDF", 3, 100, null, "");
            var property = new DocumentPropertySnapshot(71, 1, new(1, "synthetic", "", new(2026, 10, 9), false, ""), time, 1, 1, time, time, [], [], false, true, 0, DocumentPropertyFields.All);
            return Task.FromResult<ImmutableArray<ArchiveDiskOutputChoice>>([new(Guid.NewGuid(), origin, image, 11, property)]);
        }
        public async Task<DiskOutputBatchResult> ExecuteAsync(ArchiveDiskOutputInput input, CancellationToken token)
        {
            Input = input; Submits++; Entered.TrySetResult();
            if (Hold) { try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } catch (OperationCanceledException) { Cancelled = true; throw; } }
            return new(Guid.NewGuid(), input.Selected.Select(id => new DiskOutputItemResult(id, DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Unknown, DiskOutputIssue.PublicationUnconfirmed), DiskOutputCleanupStatus.Released)).ToImmutableArray());
        }
        public Task<bool> RecoverCleanupAsync(CancellationToken token) { Recoveries++; return Task.FromResult(true); }
        public ValueTask DisposeAsync() { if (Hold && !Cancelled) throw new InvalidOperationException("OwnerDisposedBeforeCancellation"); Disposed = true; return ValueTask.CompletedTask; }
    }
}
