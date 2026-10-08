using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;

namespace DocView.B15B18.GuiProof;

/// <summary>Finite actual DocView feature windows, synthetic-only ports and real WPF automation button/input events.</summary>
internal static partial class Program
{
    private static readonly List<string> passed = [];
    private static readonly List<Window> windows = [];
    private static string phase = "Startup";
    private static string root = null!;
    private static bool reviewFixes;
    private static bool completionNative;
    private static bool completionNetwork;
    private static bool completionDevices;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--native-print-worker") return NativePrintWorker.Run(args[1]);
        if (args.Length is not (1 or 2) || args.Length == 2 && args[1] is not ("--review-fixes" or "--completion-native" or "--completion-network" or "--completion-devices") || !Path.GetFullPath(args[0]).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(args[0]) || Console.ReadLine() != "RUN") return 2;
        root = Path.GetFullPath(args[0]);
        reviewFixes = args.Length == 2 && args[1] == "--review-fixes";
        completionNative = args.Length == 2 && args[1] == "--completion-native";
        completionNetwork = args.Length == 2 && args[1] == "--completion-network";
        completionDevices = args.Length == 2 && args[1] == "--completion-devices";
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var owner = new Window { Title = "DocView B15-B18 synthetic proof", Width = 940, Height = 700 };
        Task? run = null; int code = 1;
        owner.Loaded += (_, _) => run = RunAsync(owner, result => { code = result; app.Shutdown(); });
        app.Run(owner); return run?.IsCompleted == true ? code : 1;
    }

    private static async Task RunAsync(Window owner, Action<int> finish)
    {
        string? failure = null, failureCode = null; bool success = false;
        try
        {
            if (completionNative) { await CompletionNativeAsync(owner); success = true; return; }
            if (completionNetwork) { await CompletionNetworkAsync(); success = true; return; }
            if (completionDevices) { await CompletionDevicesAsync(owner); success = true; return; }
            if (reviewFixes) { await ReviewFixesAsync(owner); success = true; return; }
            phase = "MailCompose";
            var selection = Selection(OutputTransport.Email, paged: false);
            var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
            var producer = new SimulatedMailPreparation([.. selection.Items.Select(x => x.CapturedFacts)], [1, 2, 3]);
            var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore(), TimeSpan.FromSeconds(5));
            var model = new MailComposeViewModel(new(delivery, producer, new SimulatedMailTransport(endpoint)), 7,
                [new("sender@example.invalid", "Synthetic sender")], [new("recipient@example.invalid", "Synthetic recipient")], selection);
            var window = new MailComposeWindow(model, delivery.DisposeAsync) { Owner = owner }; await ShowAsync(window);
            SetText(window, "B15.Subject", "Synthetic subject"); SetText(window, "B15.Body", "Synthetic body");
            await ClickAsync(window, "B15.Send"); await UntilAsync(() => !model.IsBusy && model.Receipt is not null);
            Require(model.Receipt!.State == DeliveryState.Unknown && endpoint.Effects == 1 && producer.Held == 0, "MailUnknownHold");
            passed.Add("Mail compose/accepted response lost/source release");
            await ClickAsync(window, "B15.Send"); await UntilAsync(() => !model.IsBusy); Require(endpoint.Effects == 1, "NoDuplicateMail");
            await ClickAsync(window, "B15.Reconcile"); await UntilAsync(() => !model.IsBusy && model.Receipt?.State == DeliveryState.Accepted);
            passed.Add("Mail explicit UID reconciliation/no resend");
            await CloseAsync(window, "B15.Close");

            phase = "MailCancel";
            var cancelEndpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.WaitForCancellation };
            var cancelProducer = new SimulatedMailPreparation([.. selection.Items.Select(x => x.CapturedFacts)], [1, 2, 3]);
            var cancelDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore(), TimeSpan.FromSeconds(5));
            var cancelModel = new MailComposeViewModel(new(cancelDelivery, cancelProducer, new SimulatedMailTransport(cancelEndpoint)), 7,
                [new("sender@example.invalid", "Synthetic")], [new("recipient@example.invalid", "Synthetic")], selection);
            var cancelWindow = new MailComposeWindow(cancelModel, cancelDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(cancelWindow);
            SetText(cancelWindow, "B15.Subject", "Synthetic cancel"); await ClickAsync(cancelWindow, "B15.Send");
            await UntilAsync(() => cancelModel.IsBusy && cancelProducer.Held == 1); await ClickAsync(cancelWindow, "B15.Cancel");
            await UntilAsync(() => !cancelModel.IsBusy); Require(cancelEndpoint.Effects == 0 && cancelProducer.Held == 0, "CancelMailHold");
            passed.Add("Mail cancel/unknown boundary/no accepted effect/cleanup"); await CloseAsync(cancelWindow, "B15.Close");

            phase = "History";
            var conversations = new SimulatedMailConversations(); var session = new MailConversationSession(conversations, 7);
            var history = new MailHistoryViewModel(session, 22); var historyWindow = new MailHistoryWindow(history) { Owner = owner }; await ShowAsync(historyWindow);
            Require(conversations.Reads == 0, "LazyHistory"); await ClickAsync(historyWindow, "B15.HistoryLoad"); await UntilAsync(() => !history.IsBusy && history.Page is not null);
            Require(conversations.MessageReads == 0, "LazyMessage");
            Find<DataGrid>(historyWindow, "B15.Conversations").SelectedItem = history.Page!.Items[0];
            await ClickAsync(historyWindow, "B15.HistoryOpen"); await UntilAsync(() => !history.IsBusy && history.Message is not null);
            Require(conversations.MessageReads == 1 && Find<TextBox>(historyWindow, "B15.HistoryBody").Text.Length > 0, "ActualMessageBody");
            await ClickAsync(historyWindow, "B15.HistoryReconnect"); await UntilAsync(() => !history.IsBusy && conversations.Subscriptions == 1);
            passed.Add("Mails lazy page/owned subscription"); await CloseAsync(historyWindow, "B15.HistoryClose"); Require(conversations.Subscriptions == 0, "HistoryClose");

            phase = "Print";
            var printSelection = Selection(OutputTransport.Print, paged: true);
            var request = new PrintRequest(Guid.NewGuid(), 7, "SIMULATOR", 2, PrintOrientation.Landscape, PrintScale.Original, new(1, 2, 3, 4), true, ["Synthetic"], printSelection);
            var printProducer = new SimulatedPrintPreparation([.. printSelection.Items.Select(x => x.CapturedFacts)]);
            var printEndpoint = new SimulatedDeliveryEndpoint(); var printDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
            var printAdapter = new SyntheticPrintPdfAdapter(printEndpoint, root);
            var printing = new PrintViewModel(new(printDelivery, printProducer, printAdapter), request);
            var printWindow = new PrintWindow(printing, printDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(printWindow);
            await ClickAsync(printWindow, "B16.Preview"); await UntilAsync(() => !printing.IsBusy && printing.Preview is not null);
            Require(Find<Image>(printWindow, "B16.PreviewImage").Source is not null, "PrintPreviewPixels");
            await ClickAsync(printWindow, "B16.Submit"); await UntilAsync(() => !printing.IsBusy && printing.Receipt is not null);
            Require(printing.Receipt!.State == DeliveryState.Accepted && printEndpoint.Effects == 1 && printProducer.Held == 0, "PrintSubmitHold");
            var output = printAdapter.ResolveOutput(printing.Receipt.IntentId); Require(File.Exists(output), "PrintArtifact");
            using (var independent = UglyToad.PdfPig.PdfDocument.Open(output))
            {
                Require(independent.NumberOfPages == 3, "IndependentPdfPages");
                int[] order = [3, 1, 2];
                for (int index = 0; index < order.Length; index++)
                {
                    var text = independent.GetPage(index + 1).Text;
                    Require(text.Contains("Page " + order[index], StringComparison.Ordinal) && text.Contains("copies 2", StringComparison.Ordinal) &&
                        text.Contains("Annotations shown; groups 1", StringComparison.Ordinal), "IndependentPdfOrderAnnotations");
                }
            }
            File.WriteAllText(Path.Combine(root, "print-artifact.json"), JsonSerializer.Serialize(new { File = Path.GetFileName(output), Pages = 3, ExpectedSourcePageOrder = new[] { 3, 1, 2 }, Annotations = true, Copies = 2, IndependentParser = "PdfPig", IndependentlyVerified = true }));
            passed.Add("Print lazy preview/actual WPF pixels/submitted receipt/synthetic PDF/holds released");
            Require(!Find<Button>(printWindow, "B16.Submit").IsEnabled, "NoDuplicatePrint");
            await CloseAsync(printWindow, "B16.Close");

            phase = "Incoming";
            var incomingRoot = Path.Combine(root, "incoming"); Directory.CreateDirectory(incomingRoot);
            await File.WriteAllBytesAsync(Path.Combine(incomingRoot, "_1007153045.tif"), [1, 2, 3]);
            var incoming = new DocView.Infrastructure.DirectoryIncomingFileSource(incomingRoot, IncomingFolderKind.Scanner, Guid.NewGuid(), TimeSpan.FromMilliseconds(10));
            var importDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var import = new FakeSave();
            var acquisition = new AcquisitionViewModel(incoming, new(incoming, import, importDelivery), 7, AcquisitionMode.NewDocument, null, new SyntheticFeaturePreview());
            var incomingWindow = new IncomingFilesWindow(acquisition, importDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(incomingWindow);
            await UntilAsync(() => !acquisition.IsBusy && acquisition.Page is not null);
            var list = Find<DataGrid>(incomingWindow, "B17.Files"); list.SelectedItem = acquisition.Page!.Items[0];
            await ClickAsync(incomingWindow, "B17.Preview"); await UntilAsync(() => !acquisition.IsBusy && acquisition.Preview is not null);
            Require(Find<Image>(incomingWindow, "B17.PreviewImage").Source is not null, "IncomingPreviewPixels");
            await ClickAsync(incomingWindow, "B17.Import"); await UntilAsync(() => !acquisition.IsBusy && acquisition.Receipt is not null);
            Require(acquisition.Receipt!.State == DeliveryState.Accepted && import.Calls == 1 && File.Exists(Path.Combine(incomingRoot, "_1007153045.tif")), "ImportOriginalRetained");
            passed.Add("Incoming lazy list/stable readiness/preview/import fake/original retained"); await CloseAsync(incomingWindow, "B17.Close");

            phase = "Fax";
            var faxRow = new FaxSummary(1, 1, FaxDirection.Incoming, 0, false, false, false, DateTimeOffset.UnixEpoch,
                "Synthetic", "synthetic.tif", "Synthetic sender", "Synthetic recipient", Guid.NewGuid(), new(true, true, true, true, true));
            var faxEndpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
            var faxSource = new SimulatedFaxWorkspace(7, [faxRow], faxEndpoint); var faxDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
            var fax = new FaxViewModel(new(faxSource, faxSource, faxDelivery), new(7, 1, FaxDirection.Incoming, true), new(faxDelivery, faxSource, faxSource), renderer: new SyntheticFeaturePreview());
            var faxWindow = new FaxWindow(fax, faxDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(faxWindow);
            await UntilAsync(() => !fax.IsBusy && fax.Page is not null); var faxList = Find<DataGrid>(faxWindow, "B18.Rows"); faxList.SelectedItem = fax.Page!.Items[0];
            await ClickAsync(faxWindow, "B18.Locate"); await UntilAsync(() => !fax.IsBusy); Require(fax.Status.Contains("недоступен", StringComparison.Ordinal), "FaxLateFile");
            faxSource.FileAvailable = true; await ClickAsync(faxWindow, "B18.Locate"); await UntilAsync(() => !fax.IsBusy); Require(fax.Status == "Файл факса доступен.", "FaxArrival");
            Require(Find<Image>(faxWindow, "B18.PreviewImage").Source is not null, "FaxPreviewPixels");
            await ClickAsync(faxWindow, "B18.Spam"); await UntilAsync(() => !fax.IsBusy && fax.Receipt is not null); Require(faxSource.Mutations == 1, "FaxSpam");
            await ClickAsync(faxWindow, "B18.Refresh"); await UntilAsync(() => !fax.IsBusy); faxList.SelectedItem = fax.Page!.Items[0];
            SetText(faxWindow, "B18.Number", "SIMULATOR"); await ClickAsync(faxWindow, "B18.Send"); await UntilAsync(() => !fax.IsBusy && fax.Receipt is not null);
            Require(fax.Receipt!.State == DeliveryState.Unknown && faxEndpoint.Effects == 1 && faxSource.Held == 0, "FaxUnknown");
            await ClickAsync(faxWindow, "B18.Reconcile"); await UntilAsync(() => !fax.IsBusy && fax.Receipt?.State == DeliveryState.Accepted);
            passed.Add("Fax unsaved/late file/properties spam/fake resend unknown/reconcile/cleanup"); await CloseAsync(faxWindow, "B18.Close");
            phase = "FaxOut";
            var outgoingRow = faxRow with { Id = 2, Direction = FaxDirection.Outgoing, Status = -1 };
            var outgoingEndpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
            var outgoingSource = new SimulatedFaxWorkspace(7, [outgoingRow], outgoingEndpoint) { FileAvailable = true };
            var outgoingDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
            var outgoing = new FaxViewModel(new(outgoingSource, outgoingSource, outgoingDelivery), new(7, 1, FaxDirection.Outgoing, true),
                new(outgoingDelivery, outgoingSource, outgoingSource), renderer: new SyntheticFeaturePreview());
            var outgoingWindow = new FaxWindow(outgoing, outgoingDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(outgoingWindow);
            await UntilAsync(() => !outgoing.IsBusy && outgoing.Page is not null);
            Find<DataGrid>(outgoingWindow, "B18.Rows").SelectedItem = outgoing.Page!.Items[0];
            Require(!Find<Button>(outgoingWindow, "B18.Spam").IsEnabled && !Find<Button>(outgoingWindow, "B18.Edit").IsEnabled &&
                Find<TextBox>(outgoingWindow, "B18.Number").IsEnabled && outgoingRow.CanMarkResend, "FaxOutCapabilities");
            SetText(outgoingWindow, "B18.Number", "SIMULATOR"); await ClickAsync(outgoingWindow, "B18.Send");
            await UntilAsync(() => !outgoing.IsBusy && outgoing.Receipt?.State == DeliveryState.Unknown);
            Require(!Find<Button>(outgoingWindow, "B18.Send").IsEnabled, "FaxOutNoDuplicateSend");
            await ClickAsync(outgoingWindow, "B18.Reconcile"); await UntilAsync(() => !outgoing.IsBusy && outgoing.Receipt?.State == DeliveryState.Accepted);
            Require(outgoingEndpoint.Effects == 1 && outgoingSource.Held == 0 && outgoingSource.Mutations == 0, "FaxOutNoDuplicateOrPropertyWrite");
            passed.Add("FaxOut number enabled/incoming properties disabled/one synthetic job/unknown reconciliation");
            await CloseAsync(outgoingWindow, "B18.Close");
            Require(windows.All(x => !x.IsVisible), "ActualWindowClose"); success = true;
        }
        catch (Exception error)
        {
            failure = error.GetType().Name;
            failureCode = error is ProofAssertion assertion ? assertion.Code : error is DeliveryRefusalException refusal ? refusal.Issue.ToString() : error.GetType().Name;
            if (error.Data["NativePrintStage"] is DocView.Infrastructure.NativePrintFailureStage nativeStage && error.Data["NativePrintHResult"] is int nativeHResult)
                failureCode += $"/{nativeStage}/{nativeHResult:X8}";
        }
        finally
        {
            foreach (var window in windows.Where(x => x.IsVisible))
            {
                try { window.Close(); await UntilAsync(() => !window.IsVisible); }
                catch { success = false; failure ??= "CleanupIncomplete"; failureCode ??= "ActualWindowClose"; }
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                RuntimeProofSuccess = success,
                Passed = passed,
                FailureType = failure,
                FirstFailurePhase = success ? null : phase,
                FirstFailureCode = failureCode,
                WindowCount = windows.Count,
                ActualWindowsClosed = windows.Count(x => !x.IsVisible),
                SqlAccess = false,
                NativeTransport = false,
                NativeXpsPreparation = completionNative,
                NativeNetworkSource = completionNetwork,
                NativeScannerDiscovery = completionDevices,
                OwnedSyntheticSmbMutation = completionNetwork,
                SharedFixtureMutation = false,
                ReviewFixesOnly = reviewFixes
            }));
            finish(success ? 0 : 1);
        }
    }
    private static async Task ShowAsync(Window window)
    { windows.Add(window); window.Show(); await UntilAsync(() => window.IsLoaded && new WindowInteropHelper(window).Handle != 0); }
    private static async Task CloseAsync(Window window, string id)
    { await ClickAsync(window, id); await UntilAsync(() => !window.IsVisible); }
    private static async Task ClickAsync(Window root, string id)
    {
        var button = Find<Button>(root, id); Require(button.IsEnabled, "EnabledCommand");
        var peer = new ButtonAutomationPeer(button); ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        await root.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
    }
    private static void SetText(Window root, string id, string value)
    { var field = Find<TextBox>(root, id); var peer = new TextBoxAutomationPeer(field); ((IValueProvider)peer.GetPattern(PatternInterface.Value)).SetValue(value); }
    private static T Find<T>(DependencyObject root, string id) where T : FrameworkElement
    {
        if (root is T value && AutomationProperties.GetAutomationId(value) == id) return value;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        { try { return Find<T>(VisualTreeHelper.GetChild(root, index), id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException("Expected feature control unavailable.");
    }
    private static async Task UntilAsync(Func<bool> ready)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!ready()) { if (deadline.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("Feature scenario deadline."); await Task.Delay(10); }
    }
    private static void Require(bool condition, string code) { if (!condition) throw new ProofAssertion(code); }
    private sealed class ProofAssertion(string code) : Exception("Feature proof assertion failed.")
    { internal string Code { get; } = code; }
    private static OutputSelection Selection(OutputTransport transport, bool paged)
    {
        var artifact = Guid.NewGuid(); var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FreeFile),
            Guid.NewGuid(), paged ? 1 : 0, true, new(true, true, true), new(true, true, true));
        var geometry = new EditingPageGeometry(600, 800, 72, 72, EditingCoordinateSpace.PdfPoints);
        ImmutableArray<EditingPage> pages = [new(Guid.NewGuid(), artifact, 2, geometry, new(1), geometry.Bounds), new(Guid.NewGuid(), artifact, 0, geometry, new(0), geometry.Bounds), new(Guid.NewGuid(), artifact, 1, geometry, new(0), geometry.Bounds)];
        var item = new OutputSelectionItem(facts, true, new("Synthetic", null, true, "Synthetic", true, 0, "pdf"), paged ? OutputContentKind.Paged : OutputContentKind.OriginalFile,
            paged ? new(1, pages, EditingOutputFormat.Pdf, false, false, false, false) : null, paged ? [new(artifact, 3)] : [], OutputPageChoice.All, []);
        return new(transport, "Synthetic reason", [item]);
    }
    private sealed class FakeSave : IAcquisitionSaveConsumer
    {
        internal int Calls;
        internal bool LoseReply;
        internal AcquisitionRequest? Capture;
        public async ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        {
            foreach (var source in sources)
            { byte[] buffer = new byte[128]; int bytes = await source.Content.ReadAsync(buffer, token); Require(bytes == source.File.Length, "SyntheticRead"); }
            Calls++; Capture = request;
            if (LoseReply) throw new IOException("Synthetic response loss.");
            return new(request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "SIM-IMPORT");
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token)
        {
            Require(ReferenceEquals(Capture, request), "OriginalImportRecovery");
            return ValueTask.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "SIM-IMPORT"));
        }
    }
}
