using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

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
            try { await RunAsync(args[0], args[1]); exit = 0; }
            catch (Exception error) { failure = error.GetType().Name; File.WriteAllText(Path.Combine(args[0], "failure-stack.txt"), error.ToString()); }
            finally
            {
                File.WriteAllText(Path.Combine(args[0], "editor-transport.json"), JsonSerializer.Serialize(new
                { Success = exit == 0, FailureType = failure, Checks = checks, ActualSqlWrites = 0, ActualEwsSends = 0, ActualPrinterJobs = 0,
                    InfrastructureSha256 = Hash(typeof(EditorOutputFactsOwner).Assembly.Location), WpfSha256 = Hash(typeof(MailFeatureFactory).Assembly.Location), WorkerSha256 = Hash(args[1]) }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }
    private static async Task RunAsync(string evidence, string worker)
    {
        foreach (string directory in new[] { "mail-audit", "mail-journal", "print-journal" }) Directory.CreateDirectory(Path.Combine(evidence, directory));
        string original = Path.Combine(evidence, "original.pdf"); FixtureCorpus.WritePdf(original); string originalHash = Hash(original);
        await using var artifacts = new ProcessEditingArtifactProvider(Path.Combine(evidence, "work"), worker, new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        using var choice = artifacts.RegisterImport(original); var source = await artifacts.OpenImportAsync(choice.Selection, default);
        var ports = new Ports(source, artifacts, evidence);
        var properties = new DocumentPropertyService(ports, NullLogger<DocumentPropertyService>.Instance);
        var access = new DocumentEditingAccessService(properties, ports, NullLogger<DocumentEditingAccessService>.Instance);
        var factory = new DocumentEditingSessionFactory(access, ports, artifacts, artifacts, ports,
            NullLogger<DocumentEditingSessionFactory>.Instance, NullLogger<DocumentEditingSession>.Instance);
        await using var owners = new DocumentEditingOwnerRegistry(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        await using var host = new DocumentEditingHostService(owners, ports, NullLogger<DocumentEditingHostService>.Instance);
        var view = await host.AcquireAsync(new(ports.Origin, ports.Image), default);
        var editor = new DocumentEditorViewModel(view, NullLogger<DocumentEditorViewModel>.Instance);
        Window? main = null;
        async Task<EditorOutputFactsOwner> CaptureAsync(DocumentEditorViewModel vm, bool selected, OutputTransport channel, CancellationToken token)
        {
            try
            {
            var baseline = (await access.ReadAsync(ports.Origin, ports.Image, token)).Access!;
            var recipe = vm.CaptureArchiveSave(baseline, selected);
            var capture = new EditorTransportOutputCapture(recipe.Source, recipe.Selection, channel);
            var admission = new DocumentReleaseAdmission(ports, ports, ports, NullLogger<DocumentReleaseAdmission>.Instance);
            return await EditorOutputFactsOwner.OpenAsync(capture, owners, artifacts, ports, properties, admission, token);
            }
            catch (Exception error) { File.WriteAllText(Path.Combine(evidence, "capture-failure.txt"), error.ToString()); throw; }
        }
        async Task MailAsync(DocumentEditorViewModel vm, bool selected, CancellationToken token)
        {
            ports.MailCallbacks++; ports.Mask = 1; var facts = await CaptureAsync(vm, selected, OutputTransport.Email, token);
            var preparation = new EditorMailPreparation(facts, artifacts, new(Path.Combine(evidence, "mail-audit"), ports));
            var transport = new MailReadback(ports, facts) { Hold = !selected };
            var window = MailFeatureFactory.CreateComposer(main!, 1, [new("sender@example.invalid", "Synthetic")], [], preparation.Selection,
                new FileDeliveryAttemptStore(Path.Combine(evidence, "mail-journal")), preparation, transport, releasePreparation: preparation.DisposeAsync);
            var closed = Closed(window); window.Show();
            try
            {
                Require(new WindowInteropHelper(window).Handle != 0, "ActualMailFactoryHwnd");
                Find<TextBox>(window, "B15.To").Text = "first@example.invalid;second@example.invalid";
                Find<TextBox>(window, "B15.Subject").Text = "Synthetic edited output";
                Find<TextBox>(window, "B15.Body").Text = "<p>synthetic</p>";
                foreach (string id in new[] { "B15.To", "B15.Subject", "B15.Body" }) Find<TextBox>(window, id).GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Find<Button>(window, "B15.Send").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (transport.Hold)
                {
                    await transport.Entered.Task.WaitAsync(TimeSpan.FromSeconds(20)); await Dispatcher.Yield(DispatcherPriority.DataBind);
                    Require(!Find<Button>(window, "B15.Send").IsEnabled && !Find<TextBox>(window, "B15.To").IsEnabled, "ActiveActualMailDisablesMutationAndSecondSend");
                    window.Close(); await closed.WaitAsync(TimeSpan.FromSeconds(20));
                    Require(transport.Cancelled && transport.Sends == 1, "ActualMailCloseCancelsAndJoinsBorrowingTransport");
                    return;
                }
                await WaitAsync(() => ((MailComposeViewModel)window.DataContext).Receipt is not null);
                var receipt = ((MailComposeViewModel)window.DataContext).Receipt!;
                Require(receipt.State == DeliveryState.Accepted && transport.Sends == 1, "ActualMailUiOneFakeTransportDispatch");
                Require(ports.MailRows.Length == 2 && ports.MailAudits == 1 && ports.DownloadAudits == 0, "OriginalEmailImageRecipientMatrixWithoutDownload");
                Require(ports.MailRows.All(row => row.ActorId == 1), "OriginalEmailActorRetained");
                Find<Button>(window, "B15.Send").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Dispatcher.Yield();
                Require(transport.Sends == 1 && ports.MailAudits == 1, "AcceptedMailCannotReplay");
            }
            catch (Exception error) { File.WriteAllText(Path.Combine(evidence, "mail-ui-failure.txt"), error.ToString()); throw; }
            finally { window.Close(); await closed.WaitAsync(TimeSpan.FromSeconds(20)); }
            Require(await artifacts.IsCacheSourceCurrentAsync(source, default), "MailCloseRetainsOriginalEditorArtifact");
        }
        async Task PrintAsync(DocumentEditorViewModel vm, bool selected, CancellationToken token)
        {
            ports.PrintCallbacks++; ports.Mask = 4; var facts = await CaptureAsync(vm, selected, OutputTransport.Print, token);
            var preparation = new EditorPrintPreparation(facts, artifacts, ports, ports, "fixture-machine", true);
            var adapter = new PrintReadback(ports, facts);
            var request = new PrintRequest(Guid.NewGuid(), 1, "fixture-printer", 1, PrintOrientation.Auto, PrintScale.Fit, new(0, 0, 0, 0), true, [], preparation.Selection);
            var window = PrintFeatureFactory.Create(main!, request, new FileDeliveryAttemptStore(Path.Combine(evidence, "print-journal")), preparation, adapter,
                releaseAdapter: preparation.DisposeAsync);
            var closed = Closed(window); window.Show();
            try
            {
                Require(new WindowInteropHelper(window).Handle != 0, "ActualPrintFactoryHwnd");
                Find<Button>(window, "B16.Preview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitAsync(() => ((PrintViewModel)window.DataContext).Preview is not null);
                Require(ports.PrintAudits == 0, "ActualPreviewNoAuditOrJob");
                Find<Button>(window, "B16.Submit").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitAsync(() => ((PrintViewModel)window.DataContext).Receipt is not null);
                Require(((PrintViewModel)window.DataContext).Receipt!.State == DeliveryState.Accepted && adapter.Submits == 1,
                    "ActualPrintUiOneFakeRasterDispatch");
                Require(ports.PrintAudits == 1 && ports.LastPrintImage == ports.Image.ImageId && ports.DownloadAudits == 0, "OriginalSingleImagePrintAuditWithoutDownload");
            }
            finally { window.Close(); await closed.WaitAsync(TimeSpan.FromSeconds(20)); }
            Require(await artifacts.IsCacheSourceCurrentAsync(source, default), "PrintCloseRetainsOriginalEditorArtifact");
        }
        try
        {
            var type = typeof(MailFeatureFactory).Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorWindow", true)!;
            main = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
                [editor, NullLoggerFactory.Instance, null, null, null, null, null, null,
                    (Func<DocumentEditorViewModel, bool, CancellationToken, Task>)MailAsync, (Func<DocumentEditorViewModel, bool, CancellationToken, Task>)PrintAsync], null)!;
            main.Show(); await WaitAsync(() => editor.CanEdit && editor.Pages.Count == 3);
            Require(new WindowInteropHelper(main).Handle != 0, "ActualEditorHwnd");
            var owner = view.Owner;
            await owner.ExecuteAsync(new DeleteEditingPages([.. editor.Pages.Select(page => page.Id)]), default);
            await WaitAsync(() => editor.CanEdit && editor.Pages.All(page => !page.IsIncluded));
            Require(!Find<Button>(main, "Editor.MailSelected").IsEnabled && !Find<Button>(main, "Editor.PrintSelected").IsEnabled &&
                !Find<Button>(main, "Editor.MailAll").IsEnabled && !Find<Button>(main, "Editor.PrintAll").IsEnabled,
                "NoIncludedPagesDisablesActualAllAndSubsetCommands");
            await owner.ExecuteAsync(new UndoEditing(), default); await WaitAsync(() => editor.CanEdit && editor.Pages.All(page => page.IsIncluded));
            var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            var first = graph.Pages[0]; var second = graph.Pages[1];
            graph = (await owner.ExecuteAsync(new CropEditingPage(first.Id, graph.Revision, new(10, 10, 300, 400)), default)).State!.Graph;
            graph = (await owner.ExecuteAsync(new RotateEditingPages([first.Id], 1), default)).State!.Graph;
            graph = (await owner.ExecuteAsync(new ShiftEditingPage(second.Id, -1), default)).State!.Graph;
            graph = (await owner.ExecuteAsync(new ReadEditingAnnotations(first.Id, graph.Revision), default)).State!.Graph;
            var note = new EditingAnnotation(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(20, 30, 50, 30), "synthetic", "1",
                new(0xff000000, 0xffffff00, 1, new("Arial", 8)), "R06 preserved note", true);
            graph = (await owner.ExecuteAsync(new AddEditingAnnotation(first.Id, graph.Revision, note), default)).State!.Graph;
            long revision = graph.Revision;
            await WaitAsync(() => editor.CanEdit && editor.State?.Graph.Revision == revision);
            editor.SetSelection([first.Id, second.Id], first.Id); await Dispatcher.Yield();
            Require(editor.IsDirty && Find<Button>(main, "Editor.MailSelected").IsEnabled && Find<Button>(main, "Editor.PrintSelected").IsEnabled, "DirtyActualEditorEnablesBothCapturedSubsetCommands");
            var mailCommand = (AsyncUiCommand)Find<Button>(main, "Editor.MailSelected").Command;
            await mailCommand.ExecuteAsync();
            File.WriteAllText(Path.Combine(evidence, "toolbar-callbacks.json"), JsonSerializer.Serialize(new { ports.MailCallbacks, ports.MailAudits, ports.PrintCallbacks, ports.PrintAudits }));
            Require(ports.MailCallbacks == 1 && ports.MailAudits == 1, "EditorToolbarActuallyRunsNativeMailProducer");
            Require(editor.IsDirty && editor.State!.Graph.Revision == revision, "MailDoesNotCreateDirtyCheckpoint");
            var printCommand = (AsyncUiCommand)Find<Button>(main, "Editor.PrintSelected").Command;
            await printCommand.ExecuteAsync();
            Require(ports.PrintCallbacks == 1 && ports.PrintAudits == 1, "EditorToolbarActuallyRunsNativePrintProducer");
            Require(editor.IsDirty && editor.State!.Graph.Revision == revision, "PrintDoesNotCreateDirtyCheckpoint");
            await ((AsyncUiCommand)Find<Button>(main, "Editor.MailAll").Command).ExecuteAsync();
            Require(ports.MailCallbacks == 2 && ports.MailAudits == 2 && checks.Contains("ActualMailCloseCancelsAndJoinsBorrowingTransport"),
                "ActualEditorAllPagesEntryAndActiveCloseExecuted");
            Require(editor.IsDirty && editor.State!.Graph.Revision == revision, "CancelledMailDoesNotCreateDirtyCheckpoint");
            Require(Hash(original) == originalHash && ports.SourceOpens == 1, "OriginalBytesUntouchedAndNeverReacquiredForTransport");
        }
        finally
        {
            if (main is not null)
            {
                var closed = Closed(main); main.Close(); await closed.WaitAsync(TimeSpan.FromSeconds(20));
            }
            else { await editor.PrepareLeaveAsync(EditingLeaveReason.WindowClose, default); await editor.DisposeAsync(); }
        }
        await host.DisposeAsync(); await owners.DisposeAsync(); await artifacts.DisposeAsync();
        Require(System.Windows.Application.Current.Windows.Count == 0 && Directory.GetFiles(Path.Combine(evidence, "work"), "*", SearchOption.AllDirectories).Length == 0,
            "AllActualWindowsAndNativeArtifactLeasesDrained");
    }
    private sealed class MailReadback(Ports ports, EditorOutputFactsOwner facts) : IMailTransport
    {
        internal int Sends;
        internal bool Hold, Cancelled;
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async ValueTask<DeliveryReceipt> SendAsync(IPreparedMail prepared, CancellationToken token)
        {
            Sends++; Entered.TrySetResult();
            if (Hold)
            {
                try { await Task.Delay(Timeout.Infinite, token); }
                catch (OperationCanceledException) { Cancelled = true; throw; }
            }
            var attachment = prepared.Attachments.Single();
            string path = Path.Combine(ports.Evidence, "delivered-mail.pdf");
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true)) await attachment.Content.CopyToAsync(file, token);
            using var choice = ports.Artifacts.RegisterImport(path); await using var delivered = await ports.Artifacts.OpenImportAsync(choice.Selection, token);
            Require(delivered.NativePages.SequenceEqual(facts.Artifact.NativePages) && delivered.NativePages.Length == 2, "MailPhysicalSubsetOrderAndCroppedRotatedGeometry");
            for (int index = 0; index < delivered.NativePages.Length; index++)
            {
                var original = facts.Selection.Items[0].Editing!.Pages[index];
                var output = new EditingPage(original.Id, delivered.Id, index, delivered.NativePages[index], new(0), delivered.NativePages[index].Bounds);
                var before = await ports.Artifacts.RenderAsync(facts.Artifact, original, null, new(), 256, 256, token);
                var after = await ports.Artifacts.RenderAsync(delivered, output, null, new(), 256, 256, token);
                Require(before.Pixels.SequenceEqual(after.Pixels), "MailPhysicalPage" + index + "AppearanceMatchesFinishedEditor");
                if (index == 1)
                {
                    var notes = await ports.Artifacts.ReadAnnotationsAsync(delivered, output, token);
                    Require(notes.Marks.Any(mark => mark.Text == "R06 preserved note"), "MailPhysicalAuthoredNoteRetainedAfterEmailMark");
                }
            }
            return new(prepared.Preparation.Draft.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "synthetic-item");
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intent, int actor, CancellationToken token) => ValueTask.FromResult(new DeliveryReceipt(intent, DeliveryState.Unknown, DeliveryIssue.Unavailable));
    }
    private sealed class PrintReadback(Ports ports, EditorOutputFactsOwner facts) : IPrintAdapter
    {
        internal int Submits;
        public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint prepared, CancellationToken token)
        {
            Submits++; var raster = (IPreparedRasterPrint)prepared;
            Require(raster.OrderedPageIds.SequenceEqual(facts.Selection.Items[0].Editing!.Pages.Select(page => page.Id)) && raster.OrderedPageIds.Length == 2, "PrintPhysicalCapturedSubsetOrder");
            for (int index = 0; index < raster.OrderedPageIds.Length; index++)
            {
                var page = facts.Selection.Items[0].Editing!.Pages[index]; var actual = await raster.RenderAsync(index, 96, 96, token);
                int width = (int)Math.Ceiling(page.Geometry.Width / page.Geometry.DpiX!.Value * 96), height = (int)Math.Ceiling(page.Geometry.Height / page.Geometry.DpiY!.Value * 96);
                var expected = await ports.Artifacts.RenderAsync(facts.Artifact, page, null, new(), width, height, token);
                Require(actual.Frame.Pixels.SequenceEqual(expected.Pixels), "PrintPhysicalPage" + index + "PixelsMatchFinishedEditor");
                Require(Math.Abs(actual.WidthMillimetres - page.Geometry.Width / page.Geometry.DpiX.Value * 25.4) < .00001, "PrintPhysicalPage" + index + "CroppedWidthMillimetres");
            }
            return new(prepared.Request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "synthetic-job");
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intent, int actor, CancellationToken token) => ValueTask.FromResult(new DeliveryReceipt(intent, DeliveryState.Unknown, DeliveryIssue.Unavailable));
        public ValueTask<bool> CancelAsync(string job, CancellationToken token) => ValueTask.FromResult(true);
    }
    private sealed class Ports : IEditingArtifactProvider, IEditingArtifactOutputPreparer, IDocumentContentReader, IDocumentPropertyStore,
        IEditingAnnotationAuthorReader, IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector, IArchiveDownloadAuditWriter,
        IPrintBusinessAudit, IMailBusinessAudit, IPrinterCatalog, IEditingDraftInteraction
    {
        private readonly IEditingArtifactLease source;
        internal readonly ProcessEditingArtifactProvider Artifacts; internal readonly string Evidence;
        internal readonly DocumentReadContext Origin = new DocumentNodeContext(1);
        internal readonly DocumentImageMetadata Image;
        internal int SourceOpens, Mask = 7, MailAudits, PrintAudits, DownloadAudits, LastPrintImage, MailCallbacks, PrintCallbacks;
        internal ImmutableArray<MailAuditRow> MailRows = [];
        internal Ports(IEditingArtifactLease source, ProcessEditingArtifactProvider artifacts, string evidence)
        {
            this.source = source; Artifacts = artifacts; Evidence = evidence;
            Image = new(22, 1, DateTime.UnixEpoch, 1, DateTime.UnixEpoch, 1, 0, DateTime.UnixEpoch, 1, "PDF", source.NativePages.Length, source.Bytes, null, "");
        }
        public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token)
        { if (++SourceOpens != 1) throw new InvalidOperationException("CannotReacquireOriginalBytes"); return Task.FromResult(source); }
        public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token) => Artifacts.OpenImportAsync(selection, token);
        public Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources, CancellationToken token) => Artifacts.PrepareNativeOutputAsync(graph, sources, token);
        Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<DocumentContentSnapshot?>(new(1, Image.ImageId, false, [Image]));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int doc, int image, int page, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<DocumentPropertySnapshot?>(new(1, 1,
            new(10, "Synthetic", "R06", new(2026, 10, 9), false, ""), new DateTime(2026, 10, 9), 1, 1, DateTime.UnixEpoch, DateTime.UnixEpoch,
            [], [], false, true, 0, DocumentPropertyFields.All));
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new InvalidOperationException("NoSaveInTransportProof");
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(new(1, "synthetic"));
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? id, CancellationToken token) => Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(Mask)));
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string reason, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token)
        { DownloadAudits++; throw new InvalidOperationException("TransportCannotCallDownload"); }
        public ValueTask<int> CreateAsync(int image, string machine, string printer, string reason, CancellationToken token)
        { PrintAudits++; LastPrintImage = image; return ValueTask.FromResult(77); }
        public ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
        {
            MailAudits++; MailRows = [.. request.Plan.Items.SelectMany(item => request.Draft.Recipients.Select((_, index) => new MailAuditRow(request.Draft.IntentId,
                item.ReviewedFacts.ItemId, request.Draft.ActorId, index, 100 + index)))]; return ValueTask.FromResult(MailRows);
        }
        public ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversation, string item, CancellationToken token) => ValueTask.CompletedTask;
        public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token) => ValueTask.FromResult<ImmutableArray<string>>(["fixture-printer"]);
        public ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token) => ValueTask.FromResult(new PrintSurface(794, 1122, 0, 0, 794, 1122, 96, 96));
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
    }
    private sealed class NoArchiveReads : IArchiveLocationProvider
    { public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int doc, int image, CancellationToken token) => throw new InvalidOperationException("SyntheticImportOnly"); }
    private static Task Closed(Window window) { var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); window.Closed += (_, _) => completion.TrySetResult(); return completion.Task; }
    private static async Task WaitAsync(Func<bool> ready) { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45)); while (!ready()) await Task.Delay(30, deadline.Token); await Dispatcher.Yield(DispatcherPriority.DataBind); }
    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject
    {
        if (root is T found && AutomationProperties.GetAutomationId(found) == id) return found;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        { try { return Find<T>(VisualTreeHelper.GetChild(root, index), id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(id);
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private static void Require(bool value, string check) { if (!value) throw new InvalidOperationException(check); checks.Add(check); }
}
