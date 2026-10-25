using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static readonly List<string> checks = [];
    private static readonly List<object> outputs = [];
    private static readonly List<object> renderings = [];
    private static readonly BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly Assembly Wpf = typeof(MailComposeWindow).Assembly;
    private static string root = "", worker = "", suiteName = "";
    private static int native65SqlObserved, native65RpcObserved, native65TargetVerified, native65UiShown;
    internal static void RecordNative65Sql(SqlCommandObservation command)
    {
        Interlocked.Exchange(ref native65SqlObserved, 1);
        if (command.Operation == "Save.Native.Image") Interlocked.Exchange(ref native65RpcObserved, 1);
    }
    internal static void RecordNative65TargetVerified() => Interlocked.Exchange(ref native65TargetVerified, 1);
    private static double layoutScale = 1;
    private static void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); if (root.Length > 0) File.AppendAllText(Path.Combine(root, "progress.txt"), name + Environment.NewLine); }
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("Output directory and worker executable are required."); return 2; }
        string suite = args.Length > 4 ? args[4] : "All";
        if (suite is not ("All" or "Local" or "Archive" or "Pdf" or "Large" or "Html" or "Identity" or
            "Interaction" or "AttachmentClicks" or "AttachmentEscape" or "CallerEntry" or "Save65" or
            "Save65Rendition" or "Save65Keyboard" or "Save65CancelRace" or "Chrome" or "Save65NativePrinted" or "Save65NativeVerify" or
            "Save65NativeNewPdf" or "Save65NativeNewPdfVerify" or "Save65NativeEditor" or "Save65NativeEditorBaseline" or "Save65NativePrintedRecovery" or "Save65NativeLocalNewImage" or
            "Save65NativeNewRaster" or "Save65NativeNewRasterVerify" or "Save65NativeRasterAuthor" or "Save65NativeRemainderReview" or "Save65NativeRemainderResume" or "Save65NativeRemainderVerify" or "Save65NativeCorpus" or "Save65NativeRefusal" or "Save65GuiEntryVerify" or "Save65GuiPartVerify" or "Save65GuiFragmentVerify" or "Save65NativeCapabilityAuthor" or "Save65NativeCapability" or "Save65NativeCapabilityVerify"))
        { Console.Error.WriteLine("Unknown probe suite."); return 2; }
        bool nativeSuite = suite is "Save65NativePrinted" or "Save65NativeVerify" or "Save65NativeNewPdf" or "Save65NativeNewPdfVerify" or "Save65NativeEditor" or "Save65NativeEditorBaseline" or "Save65NativePrintedRecovery" or "Save65NativeLocalNewImage" or
            "Save65NativeNewRaster" or "Save65NativeNewRasterVerify" or "Save65NativeRasterAuthor" or "Save65NativeRemainderReview" or "Save65NativeRemainderResume" or "Save65NativeRemainderVerify" or "Save65NativeCorpus" or "Save65NativeRefusal" or "Save65GuiEntryVerify" or "Save65GuiPartVerify" or "Save65GuiFragmentVerify" or "Save65NativeCapabilityAuthor" or "Save65NativeCapability" or "Save65NativeCapabilityVerify";
        string? manifest = nativeSuite && args.Length > 5 ? args[5] : null;
        if (nativeSuite && (manifest is null || !Path.IsPathFullyQualified(manifest) || !File.Exists(manifest)))
        { Console.Error.WriteLine("An existing absolute manifest path at args[5] is mandatory for native suites."); return 2; }
        root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        worker = Path.GetFullPath(args[1]); string theme = args.Length > 2 ? args[2] : "Legacy";
        double scale = args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 1;
        layoutScale = scale;
        suiteName = suite;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 1; string? failure = null;
        app.Startup += async (_, _) =>
        {
            try
            {
                string settings = Path.Combine(root, "theme.json"); File.WriteAllText(settings, JsonSerializer.Serialize(new { UserInterface = new { Variant = theme } }));
                Wpf.GetType("DocView.Presentation.Wpf.ExperimentalVisualTheme", true)!.GetMethod("Initialize", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null, [settings]);
                if (suite is "All" or "Local") await RunLocalModes(scale);
                if (suite is "All" or "Archive") await RunArchiveModes(scale);
                if (suite is "All" or "Pdf") { await RunPdfModes(scale); await CheckCallerCopyAndCancellation(); }
                if (suite is "All" or "Large") await CheckLargeSourceLifetime();
                if (suite is "All" or "Html") await RunHtmlAndIdentityAsync();
                if (suite is "All" or "Identity") await RunIdentityModesAsync();
                if (suite == "Interaction") await RunDragInteractionAsync();
                if (suite == "AttachmentClicks") await RunAttachmentClicksAsync();
                if (suite == "AttachmentEscape") await RunAttachmentClicksAsync(true);
                if (suite == "CallerEntry") await RunCallerEntryAsync();
                if (suite == "Save65") await RunSave65Async();
                if (suite == "Save65Rendition") await RunSave65RenditionAsync();
                if (suite == "Save65Keyboard") await RunSave65ArchiveKeyboardAsync();
                if (suite == "Save65CancelRace") await RunSave65CancelRaceAsync();
                if (suite == "Save65NativePrinted") await RunSave65NativePrintedAsync(manifest!);
                if (suite == "Save65NativeVerify") await RunSave65NativeVerifyAsync(manifest!);
                if (suite == "Save65NativeNewPdf") await RunSave65NativeNewPdfAsync(manifest!);
                if (suite == "Save65NativeNewPdfVerify") await RunSave65NativeNewPdfVerifyAsync(manifest!);
                if (suite == "Save65NativeEditor") await RunSave65NativeEditorAsync(manifest!);
                if (suite == "Save65NativeEditorBaseline") await RunSave65NativeEditorBaselineAsync(manifest!);
                if (suite == "Save65NativeRemainderReview") await RunSave65NativeRemainderReviewAsync(manifest!);
                if (suite == "Save65NativeRemainderResume") await RunSave65NativeRemainderResumeAsync(manifest!);
                if (suite == "Save65NativePrintedRecovery") await RunSave65NativePrintedRecoveryAsync(manifest!);
                if (suite == "Save65NativeLocalNewImage") await RunSave65NativeLocalNewImageAsync(manifest!);
                if (suite == "Save65NativeNewRaster") await RunSave65NativeNewRasterAsync(manifest!);
                if (suite == "Save65NativeNewRasterVerify") await RunSave65NativeNewRasterVerifyAsync(manifest!);
                if (suite == "Save65NativeRasterAuthor") await RunSave65NativeRasterAuthorAsync(manifest!);
                if (suite == "Save65NativeRemainderVerify") await RunSave65NativeRemainderVerifyAsync(manifest!);
                if (suite == "Save65NativeCorpus") await RunSave65NativeCorpusAsync(manifest!);
                if (suite == "Save65NativeRefusal") await RunSave65NativeRefusalAsync(manifest!);
                if (suite == "Save65GuiEntryVerify") await RunSave65GuiEntryVerifyAsync(manifest!);
                if (suite == "Save65GuiPartVerify") await RunSave65GuiPartVerifyAsync(manifest!);
                if (suite == "Save65GuiFragmentVerify") await RunSave65GuiFragmentVerifyAsync(manifest!);
                if (suite == "Save65NativeCapabilityAuthor") await RunSave65NativeCapabilityAsync(manifest!, "Author");
                if (suite == "Save65NativeCapability") await RunSave65NativeCapabilityAsync(manifest!, "Save");
                if (suite == "Save65NativeCapabilityVerify") await RunSave65NativeCapabilityAsync(manifest!, "Verify");
                if (suite == "Chrome") await CheckPartialAdmission();
                if (!nativeSuite) CheckRichText();
                code = 0;
            }
            catch (Exception error) { failure = error.ToString(); Console.Error.WriteLine(failure); }
            finally
            {
                foreach (Window window in app.Windows.Cast<Window>().ToArray())
                    try { if (window is ImageOutputWindow owned) await owned.CloseOwnedAsync(); else window.Close(); }
                    catch (Exception error) { code = 1; failure += "\nOwned close: " + error; }
                File.WriteAllText(Path.Combine(root, "output64.json"), JsonSerializer.Serialize(new
                {
                    Passed = code == 0,
                    Failure = failure,
                    Theme = theme,
                    Suite = suite,
                    SimulatedLayoutScale = scale,
                    ActualGui = !nativeSuite || Volatile.Read(ref native65UiShown) != 0,
                    NativeWorker = worker,
                    ProductionSql = false,
                    RealSql = Volatile.Read(ref native65SqlObserved) != 0,
                    NativeArchiveRpc = Volatile.Read(ref native65RpcObserved) != 0,
                    DedicatedTestStand = Volatile.Read(ref native65TargetVerified) != 0,
                    ProductionDataAccess = false,
                    NativeFixtureSuite = nativeSuite,
                    RealMail = false,
                    Checks = checks,
                    Outputs = outputs,
                    Renderings = renderings,
                    Backend = Wpf.GetCustomAttributes<AssemblyMetadataAttribute>().Single(x => x.Key == "DocViewTiffBackend").Value,
                    DatabaseActivity.ActiveCount
                }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(code);
            }
        };
        app.Run(); return code;
    }
    private static async Task Wait(Func<bool> condition, int milliseconds = 30000)
    { using var limit = new CancellationTokenSource(milliseconds); while (!condition()) await Task.Delay(20, limit.Token); }
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static T Find<T>(DependencyObject owner, string id) where T : DependencyObject => Visuals(owner).OfType<T>().Single(x => AutomationProperties.GetAutomationId(x) == id);
    private static async Task Click(DependencyObject owner, string id)
    {
        Button? button = null;
        await Wait(() => (button = Visuals(owner).OfType<Button>().SingleOrDefault(x => AutomationProperties.GetAutomationId(x) == id))?.IsEnabled == true);
        ((IInvokeProvider)new ButtonAutomationPeer(button!).GetPattern(PatternInterface.Invoke)).Invoke();
    }
    private static async Task Settle(Window window) { await Task.Delay(80); window.UpdateLayout(); }
    private static void Capture(Window window, string name)
    {
        window.UpdateLayout(); var visual = (Visual)window.Content;
        var content = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(window);
        renderings.Add(new
        {
            Name = name,
            RuntimeDpiScaleX = dpi.DpiScaleX,
            RuntimeDpiScaleY = dpi.DpiScaleY,
            WindowWidth = window.ActualWidth,
            WindowHeight = window.ActualHeight,
            ContentWidth = content.ActualWidth,
            ContentHeight = content.ActualHeight,
            SimulatedLayoutScale = layoutScale,
            RenderTargetDpi = 96
        });
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual); using var stream = File.Create(Path.Combine(root, name)); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); encoder.Save(stream);
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private static async Task RunLocalModes(double scale)
    {
        string original = Path.Combine(root, "original.tif"), other = Path.Combine(root, "other.tif"), pdf = Path.Combine(root, "original.pdf");
        FixtureCorpus.WriteTiff(original, 64, 96, 3); FixtureCorpus.WriteTiff(other, 72, 100, 2); FixtureCorpus.WritePdf(pdf);
        string before = Hash(original), otherBefore = Hash(other), pdfBefore = Hash(pdf);
        var captureTransport = new CaptureTransport(root);
        foreach (var mode in new[] { OutputTransport.Download, OutputTransport.Email })
        {
            string modeRoot = Path.Combine(root, mode.ToString()); Directory.CreateDirectory(modeRoot);
            var provider = new ProcessEditingArtifactProvider(Path.Combine(modeRoot, "work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            var workspace = new ImageOutputWorkspace(provider, null!, null!, null!, new Authors(), 7, "owned-fixture", NullLoggerFactory.Instance);
            foreach (var path in new[] { original, other })
            {
                using var registration = provider.RegisterImport(path);
                await workspace.AddLocalAsync(registration.Selection, Path.GetFileName(path), OutputLocalProvenance.ImageFolder, default);
            }
            DeliveryCoordinator? delivery = null; MailComposeViewModel? mail = null;
            if (mode == OutputTransport.Email)
            {
                delivery = new(new SimulatedDeliveryAttemptStore());
                mail = new(new(delivery, workspace, captureTransport), 7, [new("sender@example.invalid", "Sender")], [new("recipient@example.invalid", "Recipient")],
                    new(mode, "", [.. workspace.Items.Select(x => x.Initial)]))
                { Subject = "Synthetic prepared attachments", HtmlBody = "<p><b>Formatted text</b></p>" };
            }
            var ownedDelivery = delivery;
            var model = new ImageOutputViewModel(mode, workspace, NullLoggerFactory.Instance, mail,
                release: ownedDelivery is null ? null : () => ownedDelivery.DisposeAsync());
            var window = new ImageOutputWindow(model, NullLoggerFactory.Instance);
            if (scale != 1) ((FrameworkElement)window.Content).LayoutTransform = new ScaleTransform(scale, scale);
            window.Show(); await Wait(() => model.Items.Count == 2 && model.Items.All(x => x.Editor?.CanEdit == true)); await Settle(window);
            var tabs = Find<TabControl>(window, "Output.Tabs"); tabs.SelectedIndex = 0; await Settle(window);
            var edited = model.Items.Single(x => x.Source.Initial.Name.RawDisplayName == "original.tif");
            model.Selected = edited; await Settle(window);
            edited.Editor!.SetSelection([edited.Editor.Pages[1].Id]); await Settle(window);
            await Click(window, "Editor.RotateRight"); await Wait(() => edited.Editor.CanEdit && edited.Editor.Pages[1].Transform.QuarterTurns == 1);
            Check(edited.Editor.Pages[0].Transform.QuarterTurns == 0 && edited.Editor.Pages[2].Transform.QuarterTurns == 0, mode + ":OnlySelectedPageRotated");
            Find<TextBox>(window, "Output.Name").Text = "edited";
            Find<ComboBox>(window, "Output.PageMode").SelectedValue = ImageOutputPageMode.List;
            Find<TextBox>(window, "Output.Pages").Text = "2,3";
            var second = model.Items.Single(x => !ReferenceEquals(x, edited)); model.Selected = second; await Settle(window); model.Selected = edited; await Settle(window);
            Check(edited.Name == "edited" && edited.PageMode == ImageOutputPageMode.List && edited.Pages == "2,3" && edited.Editor.Pages[1].Transform.QuarterTurns == 1,
                mode + ":SwitchImageRetainsNamePagesAndPhysicalEdit");
            long beforeCancel = edited.Editor.State!.Graph.Revision;
            await Wait(() => model.Items.All(row => row.Editor is { CanEdit: true, State: { } state } owner && owner.IsRevisionCurrent(state.Graph.Revision)));
            await Click(window, "Output.ApplyAllImages");
            await Wait(() => System.Windows.Application.Current.Windows.Cast<Window>().Any(x => AutomationProperties.GetAutomationId(x) == "Editor.Apply.Window"));
            var applyDialog = System.Windows.Application.Current.Windows.Cast<Window>().Single(x => AutomationProperties.GetAutomationId(x) == "Editor.Apply.Window");
            await Click(applyDialog, "Editor.Apply.Cancel"); await Wait(() => !applyDialog.IsVisible && window.IsEnabled);
            Check(edited.Editor.State!.Graph.Revision == beforeCancel, mode + ":ActualApplyDialogCancelDoesNotMutateDraft");
            await edited.Editor.ColorCommand.ExecuteAsync(EditingColorMode.Grayscale); await Wait(() => edited.Editor.CanEdit);
            await Wait(() => model.Items.All(row => row.Editor is { CanEdit: true, State: { } state } owner && owner.IsRevisionCurrent(state.Graph.Revision)));
            await Click(window, "Output.ApplyAllImages");
            await Wait(() => System.Windows.Application.Current.Windows.Cast<Window>().Any(x => AutomationProperties.GetAutomationId(x) == "Editor.Apply.Window"));
            applyDialog = System.Windows.Application.Current.Windows.Cast<Window>().Single(x => AutomationProperties.GetAutomationId(x) == "Editor.Apply.Window");
            Find<CheckBox>(applyDialog, "Editor.Apply.Color").IsChecked = true;
            Find<CheckBox>(applyDialog, "Editor.Apply.Annotations").IsChecked = false;
            Find<CheckBox>(applyDialog, "Editor.Apply.Stamps").IsChecked = false;
            Find<CheckBox>(applyDialog, "Editor.Apply.Format").IsChecked = false;
            if (Visuals(applyDialog).OfType<CheckBox>().SingleOrDefault(x => AutomationProperties.GetAutomationId(x) == "Editor.Apply.ApplyToAll") is { } allPages) allPages.IsChecked = true;
            await Click(applyDialog, "Editor.Apply.OK"); await Wait(() => !applyDialog.IsVisible && !model.IsBusy && model.Items.All(x => x.Editor?.CanEdit == true));
            Check(model.Items.All(x => x.Editor!.Pages.All(page => page.Color == EditingColorMode.Grayscale)), mode + ":ActualApplyDialogAppliesCapturedColorToAllImagePages");
            var check = Visuals(Find<TreeView>(window, "Output.Images")).OfType<CheckBox>().First(x => x.IsChecked == true);
            check.IsChecked = false; await Settle(window);
            Check(((ListBox)typeof(ImageOutputWindow).GetField("files", Instance)!.GetValue(window)!).Items.Count == 1, mode + ":InclusionUpdatesAttachmentsImmediately");
            check.IsChecked = true; await Settle(window);
            Check(((ListBox)typeof(ImageOutputWindow).GetField("files", Instance)!.GetValue(window)!).Items.Count == 2, mode + ":ReincludeRetainsFiles");
            await Wait(() => model.Items.All(row => row.Editor is { CanEdit: true, State: { } current } editor &&
                editor.IsRevisionCurrent(current.Graph.Revision)));
            await model.ApplyParametersAsync(true);
            Check(model.Items.All(x => x.Editor!.State!.Graph.Format == EditingOutputFormat.Tiff), mode + ":BatchOutputParametersApplied");
            foreach (double width in new[] { 700d, 1000d }) { window.Width = width; await Settle(window); Capture(window, $"{mode}-edit-{width}.png"); }
            tabs.SelectedIndex = 1; await Settle(window); Capture(window, $"{mode}-header.png");
            string destination = Path.Combine(modeRoot, "target"); Directory.CreateDirectory(destination);
            if (mode == OutputTransport.Download)
            {
                model.Directory = Path.Combine(modeRoot, "missing"); model.Reason = "synthetic output proof";
                await model.ExecuteAsync(); Check(model.CanEdit && !model.IsSealed, "Disk:InvalidDestinationLeavesEditableBeforeSeal");
                model.Directory = destination;
            }
            await Click(window, mode == OutputTransport.Email ? "B15.Send" : "ArchiveOutput.Save");
            await Wait(() => model.IsSealed && !model.IsBusy, 90000);
            Check(mode == OutputTransport.Email ? mail!.Receipt?.State == DeliveryState.Accepted : Directory.GetFiles(destination).Length == 2,
                mode + ":ActualReleaseSucceeded:" + model.Status);
            string editedOutput = mode == OutputTransport.Email ? captureTransport.Files.Single(x => Path.GetFileName(x) == "edited.Tiff") : Path.Combine(destination, "edited.Tiff");
            CheckTiff(editedOutput, [(96, 64), (64, 96)], mode.ToString());
            outputs.Add(new { Mode = mode.ToString(), Path = editedOutput, Sha256 = Hash(editedOutput), OriginalHash = before });
            Check(!model.CanEdit, mode + ":FrozenAfterOneRelease");
            await model.ExecuteAsync(); Check(mode != OutputTransport.Email || captureTransport.Sends == 1, mode + ":NoSecondRelease");
            await window.CloseOwnedAsync(); await provider.DisposeAsync();
            Check(!window.IsVisible, mode + ":ActualWindowClosedAfterDrain");
        }
        Check(before == Hash(original) && otherBefore == Hash(other) && pdfBefore == Hash(pdf), "OriginalFilesUnchangedAfterBothModes");
        Check(DatabaseActivity.ActiveCount == 0, "NoDatabaseActivityRemains");
    }
    private static void CheckTiff(string path, (int Width, int Height)[] expected, string mode)
    {
        using var stream = File.OpenRead(path); var decoder = new TiffBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        Check(decoder.Frames.Count == expected.Length, mode + ":ActualSelectedPageCount");
        for (int i = 0; i < expected.Length; i++) Check(decoder.Frames[i].PixelWidth == expected[i].Width && decoder.Frames[i].PixelHeight == expected[i].Height,
            mode + $":ActualGeometry[{i}]={decoder.Frames[i].PixelWidth}x{decoder.Frames[i].PixelHeight}");
    }
    private static void CheckRichText()
    {
        var type = Wpf.GetType("DocView.Presentation.Wpf.MailRichTextEditor", true)!;
        string html = "<p>Visible &copy; <b>bold <i>nested</i></b><br>last";
        string? captured = null;
        var view = (FrameworkElement)Activator.CreateInstance(type, Instance, null, [html, (Action<string>)(value => captured = value)], null)!;
        var input = Visuals(view).OfType<RichTextBox>().Single();
        input.AppendText(" appended");
        Check(captured is not null && captured.Contains("bold") && captured.Contains("<b") && captured.Contains("<i") && !captured.Contains("<FlowDocument"), "RichBody:MalformedHtmlEntitiesAndNestedFormattingRetainedAsHtml");
    }
    private sealed class CaptureTransport(string directory) : IMailTransport
    {
        internal readonly List<string> Files = []; internal int Sends;
        internal readonly List<MailDraft> Drafts = [];
        public async ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token)
        {
            Sends++;
            Drafts.Add(preparation.Preparation.Draft);
            string folder = Path.Combine(directory, "captured-mail"); Directory.CreateDirectory(folder);
            foreach (var item in preparation.Attachments)
            {
                var plan = preparation.Preparation.Plan.Items.Single(x => x.ReviewedFacts.ItemId == item.ItemId);
                string file = Path.Combine(folder, plan.LogicalFileName); await using var target = File.Create(file);
                await item.Content.CopyToAsync(target, token); Check(target.Length == item.Length, "Mail:CapturedAttachmentLengthMatchesReceipt"); Files.Add(file);
            }
            return new(preparation.Preparation.Draft.IntentId, DeliveryState.Accepted, DeliveryIssue.None, RemoteId: "capture-only");
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) => ValueTask.FromResult(new DeliveryReceipt(intentId, DeliveryState.Accepted, DeliveryIssue.None, RemoteId: "capture-only"));
    }
    private sealed class NoArchive : IArchiveLocationProvider
    { public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => throw new InvalidOperationException("No archive read"); }
    private sealed class Authors : IEditingAnnotationAuthorReader
    { public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(new(7, "Synthetic")); }
}
