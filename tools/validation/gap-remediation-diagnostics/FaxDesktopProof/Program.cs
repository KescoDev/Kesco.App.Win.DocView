using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;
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
using DocView.Presentation.Wpf;
using DocView.Simulation;

internal static class Program
{
    private static readonly List<string> checks = [];
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(app, args[0]); exit = 0; }
            catch (Exception error) { failure = error.GetType().Name; if (error is InvalidOperationException) Console.Error.WriteLine(error.Message); }
            finally
            {
                foreach (Window own in app.Windows.Cast<Window>().ToArray()) own.Close();
                await WaitAsync(() => app.Windows.Count == 0);
                File.WriteAllText(Path.Combine(args[0], "fax-desktop.json"), JsonSerializer.Serialize(new
                {
                    Success = exit == 0, Scope = "ActualFaxWindowWithSyntheticPortsNoNativeSqlMailOrFax",
                    Checks = checks, FailureType = failure, RemainingOwnWindows = app.Windows.Count,
                    WpfAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(FaxWindow).Assembly.Location)))
                }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }

    private static async Task RunAsync(System.Windows.Application app, string evidence)
    {
        var source = new Fixture(); await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        int composers = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishComposer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var model = new FaxViewModel(new(source, source, delivery), new(7, 9, FaxDirection.Incoming, false),
            save: (_, _) => throw new InvalidOperationException("ProofMustNeverSave"), composeMail: async (_, token) =>
            { composers++; entered.TrySetResult(); await finishComposer.Task.WaitAsync(token); });
        var window = new FaxWindow(model); window.Show();
        await WaitAsync(() => model.Page is not null && !model.IsBusy);
        Require(new WindowInteropHelper(window).Handle != 0, "ActualFaxHwnd");
        var grid = Find<DataGrid>(window, "B18.Rows"); var save = Find<Button>(window, "B18.Save"); var mail = Find<Button>(window, "B18.Mail");
        Require(!save.IsEnabled && !mail.IsEnabled, "EmptySelectionDisablesSaveMail");
        grid.SelectedItem = model.Page!.Items[0];
        Require(save.IsEnabled && mail.IsEnabled, "SingleSelectionEnablesIndependentActions");
        Require(Find<ItemsControl>(window, "B18.Properties").Items.Cast<FaxPropertyDisplay>().Any(value => value.Label == "CSID" && value.Value == "synthetic-csid"), "FullSourcePropertiesInActualPane");
        mail.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Require(model.IsBusy && !save.IsEnabled && !mail.IsEnabled && composers == 1, "BusyComposerBlocksConflictingActions");
        finishComposer.TrySetResult(); await WaitAsync(() => !model.IsBusy);
        grid.SelectedItems.Add(model.Page.Items[1]);
        Require(!save.IsEnabled && !mail.IsEnabled && Find<Button>(window, "B18.Read").IsEnabled, "MultipleSelectionOnlyAdmitsCapturedReadBatch");
        Find<Button>(window, "B18.Read").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => !model.IsBusy && source.BatchWrites == 1);
        Require(model.Selected is null && model.Selection.IsEmpty && source.Rows.Take(2).All(row => row.Read), "CapturedBatchReadAndRefreshClearSelection");
        grid.SelectedItem = model.Page!.Items[0]; Find<Button>(window, "B18.Unread").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => !model.IsBusy && source.BatchWrites == 2);
        Require(!source.Rows[0].Read && source.Rows[1].Read, "UnreadToggleCapturesOnlySelectedRow");
        grid.SelectedItem = model.Page!.Items[2];
        Require(!save.IsEnabled && !mail.IsEnabled && !Find<Button>(window, "B18.Read").IsEnabled, "DeniedSelectionHasNoMutationSaveMail");
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(evidence, "fax-properties.png"))) encoder.Save(stream);
        window.Close(); await WaitAsync(() => app.Windows.Count == 0); Require(true, "ActualCloseAndModelDrain");
    }

    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject
    {
        if (root is T typed && AutomationProperties.GetAutomationId(root) == id) return typed;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        { try { return Find<T>(VisualTreeHelper.GetChild(root, index), id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(id);
    }
    private static async Task WaitAsync(Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(10, deadline.Token);
    }
    private static void Require(bool condition, string code) { if (!condition) throw new InvalidOperationException(code); checks.Add(code); }
    private sealed class Fixture : IFaxWorkspaceStore, IFaxFileLocator
    {
        internal readonly List<FaxSummary> Rows = Enumerable.Range(1, 3).Select(id => new FaxSummary(id, 9, FaxDirection.Incoming,
            0, id == 2, false, false, DateTimeOffset.UtcNow, "Synthetic fax", "synthetic.tif", "Synthetic sender", "Synthetic recipient",
            Guid.NewGuid(), new(true, id != 3, id != 3, id != 3, false))
        { Facts = new("synthetic-csid", "synthetic-from", "synthetic-to", "3", "14400", "25", "2", "", 7, DateTimeOffset.UtcNow, "", "Synthetic operator") }).ToList();
        internal int BatchWrites;
        public ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token) => ValueTask.FromResult(new FaxPage([.. Rows], false));
        public ValueTask<FaxSummary?> ReadAsync(int actorId, int faxId, CancellationToken token) => ValueTask.FromResult(Rows.FirstOrDefault(row => row.Id == faxId));
        public ValueTask<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token) => throw new InvalidOperationException("UnrelatedMutationMustNotRun");
        public ValueTask<DeliveryReceipt> SetReadBatchAsync(FaxReadBatch batch, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            foreach (var target in batch.Targets)
            { int index = Rows.FindIndex(row => row.Id == target.Id); Rows[index] = Rows[index] with { Read = batch.Value, Version = Guid.NewGuid() }; }
            BatchWrites++; return ValueTask.FromResult(new DeliveryReceipt(batch.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "SYNTHETIC"));
        }
        public ValueTask<IIncomingFileRead?> OpenAsync(int actorId, FaxSummary fax, CancellationToken token) => ValueTask.FromResult<IIncomingFileRead?>(null);
    }
}
