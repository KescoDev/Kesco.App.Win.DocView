using System.Buffers.Binary;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PageRequest = DocView.Imaging.Contracts.PageRequest;

internal static class Program
{
    static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly List<object> Receipts = [];
    static CancellationToken token;
    [STAThread] static int Main(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--render", StringComparison.Ordinal)) return OldWorker(args.Length != 0);
        if (args.Length is not (3 or 4)) return 2;
        bool editorRetryOnly = args.Length == 4 && args[3] == "--editor-retry-only";
        string worker = Path.GetFullPath(args[0]), root = Path.GetFullPath(args[1]); Directory.CreateDirectory(root);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "Agent B52 owned actual viewer/editor", Width = 1000, Height = 750 };
        int code = 1; string? failure = null;
        window.Loaded += async (_, _) =>
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4)); token = deadline.Token;
                await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs"), Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
                using var logs = DocViewLoggingComposition.CreateFactory(sink);
                if (editorRetryOnly) await EditorRetryFixture(window, worker, root, logs);
                else {
                await OldAcknowledgement(root, logs);
                foreach (string format in new[] { "TIF", "PDF" }) await Run(window, worker, Path.Combine(root, format), format, logs);
                await RetryLoop(window, worker, Path.Combine(root, "retry"), logs);
                }
                code = 0;
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                File.WriteAllText(Path.Combine(root, "proof.json"), JsonSerializer.Serialize(new { Passed = code == 0, Failure = failure, Backend = args[2],
                    ActualViewerViaRegistry = !editorRetryOnly, ActualDocumentEditorSurface = true, ControlledMetadataAndAuthorization = true,
                    ActualSql = false, OriginalIncidentFiles = false, WorkerExeSha256 = Hash(worker), WorkerDllSha256 = Hash(Path.ChangeExtension(worker, ".dll")), Receipts }, new JsonSerializerOptions { WriteIndented = true }));
                window.Content = null; window.Close(); app.Shutdown(code);
            }
        };
        app.Run(window); return code;
    }
    static int OldWorker(bool once)
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        try
        {
            do
            {
                byte[] prefix = new byte[4]; int first = input.ReadByte(); if (first < 0) return 0; prefix[0] = (byte)first; input.ReadExactly(prefix.AsSpan(1));
                int size = BinaryPrimitives.ReadInt32LittleEndian(prefix); if (size is < 1 or > PageProtocol.MaxHeaderBytes) return 3;
                byte[] request = new byte[size]; input.ReadExactly(request); var page = JsonSerializer.Deserialize<PageRequest>(request)!;
                // Intentionally old protocol: Purpose is absent. This peer is solely a negative transport control.
                byte[] reply = JsonSerializer.SerializeToUtf8Bytes(new { PageCount = page.ExpectedPages, Width = 1, Height = 1, ByteCount = 4, Error = (string?)null, DecodeMilliseconds = 0L });
                BinaryPrimitives.WriteInt32LittleEndian(prefix, reply.Length); output.Write(prefix); output.Write(reply); output.Write(new byte[] { 0, 0, 0, 255 }); output.Flush();
            } while (!once);
            return 0;
        }
        catch { return 3; }
    }
    static async Task OldAcknowledgement(string root, ILoggerFactory logs)
    {
        string peer = Environment.ProcessPath!;
        await using var renderer = new ProcessPageRenderer(peer, logs.CreateLogger<ProcessPageRenderer>());
        bool viewerRefused = false, editorRefused = false;
        try { await renderer.RenderThumbnailAsync(new(10, 1, "TIF", 1, [root], 100), 0, 240, 320, 0, token); }
        catch (PreviewException) { viewerRefused = true; }
        var type = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = type.GetConstructors(Fields | BindingFlags.Public).Single().Invoke([peer, logs.CreateLogger("B52.OldPeer")]);
        try
        {
            var task = (Task<PageFrame>)type.GetMethod("RenderAsync", Fields)!.Invoke(transport, [new PageRequest(Path.Combine(root, "unused.tif"), 0, 240, 320, ExpectedBytes: 100, ExpectedFormat: "TIF", ExpectedPages: 1, Purpose: PageRenderPurpose.Thumbnail), token])!;
            await task;
        }
        catch (Exception error) when (error is PreviewException or InvalidDataException || error.GetType().Name == "EditingPageRenderFailureException") { editorRefused = true; }
        Assert(viewerRefused && editorRefused, "Old worker acknowledgement was admitted");
        Receipts.Add(new { Phase = "old-worker-ack-negative", ActualStdioPeer = true, ViewerRefused = viewerRefused, EditorTransportRefused = editorRefused, OldPeerIsSynthetic = true });
    }
    static async Task RetryLoop(Window window, string worker, string root, ILoggerFactory logs)
    {
        string archive = Path.Combine(root, "archive"), source = Path.Combine(archive, "0000", "00000010.tif"); Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        Assembly.Load("WorkerProof").GetType("Fixtures", true)!.GetMethod("VisibleWang", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [source]); RepeatTiff(source, 4);
        string original = Hash(source); var at = new DateTime(2026, 10, 1); var bad = new DocumentImageMetadata(10, 1, at, 1, at, 1, 1, at, 1, "TIF", 5, new FileInfo(source).Length, null, "");
        int reads = 0; var store = new SimulatedDocumentContent((_, _, ct) => { ct.ThrowIfCancellationRequested(); reads++; return Task.FromResult(true); }); store.Set(new(1, 10, false, [bad]));
        var copies = new Copies(archive); var renderers = new List<CountingRenderer>();
        await using var sessions = new DocumentSessionRegistry(store, copies, () => { var r = new CountingRenderer(new ProcessPageRenderer(worker, logs.CreateLogger<ProcessPageRenderer>(), 1251)); renderers.Add(r); return r; }, logs.CreateLogger<DocumentContentCatalog>());
        await using var preview = new PreviewViewModel(sessions, logs.CreateLogger<PreviewViewModel>());
        var type = Wpf("DocumentContentSurface"); var surface = (FrameworkElement)type.GetConstructors(Fields).Single().Invoke([preview, logs.CreateLogger("B52.Retry"), null, null, null, false, null, null, null, null, false]); window.Content = surface;
        var scope = new DocumentNodeContext(1); var details = new DocumentDetails(1, "Controlled retry", "Type", "1", null, "", 0, 10, default, default);
        try
        {
            await preview.SelectContextAsync(scope, details, token); await Until(window, () => !string.IsNullOrEmpty(preview.Thumbnails?.Error)); await Settle(window);
            var controller = preview.Thumbnails!; int before = renderers.Sum(r => r.Thumbnails), beforeReads = reads;
            Assert(before == 1, "Error layout already caused duplicate thumbnail decode");
            var lane = Field(surface, "thumbnails"); var list = (ListBox)Field(lane, "pages");
            for (int i = 0; i < 50; i++)
            {
                list.Focus(); System.Windows.Input.Keyboard.Focus(list); window.Height += i % 2 == 0 ? 8 : -8;
                await controller.SetViewportAsync(scope, bad, i % 2 == 0 ? [0, 1, 2, 3] : [0, 1, 2, 3, 4], token: token);
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Background);
            }
            await Settle(window); Assert(renderers.Sum(r => r.Thumbnails) == before && reads == beforeReads, "Terminal geometry/focus loop performed IO");
            Assert(!string.IsNullOrEmpty(controller.Error), "Layout cleared error");
            var status = (TextBlock)Field(lane, "status"); Assert(status.ActualHeight > 0 && status.Text.Length > 0, "Actual error unavailable");
            await preview.RefreshContextAsync(scope, details, token); await Until(window, () => !string.IsNullOrEmpty(preview.Thumbnails?.Error)); await Settle(window);
            Assert(renderers.Sum(r => r.Thumbnails) == before + 1, "Explicit refresh caused cascade or no attempt");
            long suppressed = controller.RetrySuppressedCount;
            store.Set(new(1, 10, false, [bad with { Pages = 4, ModifiedAt = at.AddMinutes(1) }]));
            await preview.RefreshContextAsync(scope, details, token); await Until(window, () => Images(surface, "Preview.ThumbnailImage.").Count > 0 && Images(surface, "Preview.ThumbnailImage.").All(i => i.Source is BitmapSource));
            Assert(string.IsNullOrEmpty(preview.Thumbnails!.Error), "Corrected source did not recover");
            Receipts.Add(new { Route = "ACTUAL_VIEWER", Phase = "B52-RETRY", ExpectedPages = 5, ActualPages = 4, FocusAndLayoutAlternations = 50,
                AfterFirstFailureAdditionalThumbnailDecode = 0, AdditionalMetadataReads = 0, ExplicitRefreshAttempts = 1, Suppressed = suppressed, ErrorRemainedVisible = true, CorrectedControlledMetadataRecovered = true,
                OriginalDocumentMismatchCause = "NOT_VERIFIED: synthetic metadata correction is not a proposed real DB fix", SourceUnchanged = Hash(source) == original });
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; }
    }
    static async Task Run(Window window, string worker, string root, string format, ILoggerFactory logs)
    {
        Directory.CreateDirectory(root); string archive = Path.Combine(root, "archive"), source = Path.Combine(archive, "0000", "00000010." + format.ToLowerInvariant());
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        var fixtures = Assembly.Load("WorkerProof").GetType("Fixtures", true)!;
        fixtures.GetMethod(format == "TIF" ? "VisibleWang" : "Pdf", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [source]);
        if (format == "TIF") RepeatTiff(source, 8);
        string original = Hash(source); int count = format == "TIF" ? 8 : 1; var at = new DateTime(2026, 10, 1);
        var image = new DocumentImageMetadata(10, 1, at, 1, at, 1, 1, at, 1, format, count, new FileInfo(source).Length, null, "");
        var scope = new DocumentNodeContext(1); var copies = new Copies(archive);
        var store = new SimulatedDocumentContent((_, _, ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult(true); }); store.Set(new(1, 10, false, [image]));
        await using var stampWorker = new ProcessEditingArtifactProvider(Path.Combine(root, "overlay-owned"), worker, copies, logs.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
        var overlay = new Overlay(stampWorker, format); var renderers = new List<CountingRenderer>();
        await using (var sessions = new DocumentSessionRegistry(store, copies, () => { var renderer = new CountingRenderer(new ProcessPageRenderer(worker, logs.CreateLogger<ProcessPageRenderer>(), 1251)); renderers.Add(renderer); return renderer; }, logs.CreateLogger<DocumentContentCatalog>(), overlays: overlay))
        await using (var preview = new PreviewViewModel(sessions, logs.CreateLogger<PreviewViewModel>()))
        {
            var type = Wpf("DocumentContentSurface");
            var surface = (FrameworkElement)type.GetConstructors(Fields).Single().Invoke([preview, logs.CreateLogger("B52.Viewer"), null, null, null, false, null, null, null, null, false]);
            window.Content = surface;
            try
            {
                await preview.SelectContextAsync(scope, new(1, "Controlled B52", "Type", "1", null, "", 0, 10, default, default), token);
                await Until(window, () => Images(surface, "Preview.ThumbnailImage.").Count > 0 && Images(surface, "Preview.ThumbnailImage.").All(i => i.Source is BitmapSource));
                var main = (Image)Field(surface, "page"); CheckLayers((BitmapSource)main.Source!, true, format);
                foreach (var bitmap in Images(surface, "Preview.ThumbnailImage.").Select(i => (BitmapSource)i.Source!)) CheckLayers(bitmap, false, format);
                int thumbs = renderers.Sum(r => r.Thumbnails), layers = overlay.Calls;
                var stable = Snapshot(surface, "Preview.ThumbnailImage.");
                var area = (Grid)Field(surface, "imageArea"); var width = area.ColumnDefinitions[0].Width;
                area.ColumnDefinitions[0].Width = new(width.Value + 8); window.Width -= 8; window.Height -= 8;
                await Settle(window); Assert(renderers.Sum(r => r.Thumbnails) == thumbs, "Viewer unchanged set decoded thumbnails");
                SameBitmaps(stable, Snapshot(surface, "Preview.ThumbnailImage."));
                Receipts.Add(new { Route = "ACTUAL_VIEWER", Format = format, Phase = "layers-and-resize", BaseThumbnails = thumbs, MainCompositionsBeforeResize = layers,
                    AdditionalThumbnailDecodes = renderers.Sum(r => r.Thumbnails) - thumbs, UnchangedBitmapReferences = stable.Count,
                    ThumbnailSignatureRead = 0, ThumbnailStampPage = 0, ThumbnailOverlayAppearance = 0, Counters = "Controlled ports, NOT SQL evidence" });
                if (count > 1)
                {
                    var lane = Field(surface, "thumbnails"); var list = (ListBox)Field(lane, "pages");
                    list.ScrollIntoView(count - 1); await Until(window, () => Images(surface, "Preview.ThumbnailImage.").Any(i => AutomationProperties.GetAutomationId(i) == "Preview.ThumbnailImage.8" && i.Source is BitmapSource));
                    list.ScrollIntoView(0); await Until(window, () => Images(surface, "Preview.ThumbnailImage.").Any(i => AutomationProperties.GetAutomationId(i) == "Preview.ThumbnailImage.1" && i.Source is BitmapSource));
                    await preview.GoToPageAsync("2"); await Settle(window); CheckLayers((BitmapSource)main.Source!, true, format);
                    Receipts.Add(new { Route = "ACTUAL_VIEWER", Format = format, Phase = "real-lane-scroll-back-and-selection", renderers[0].Thumbnails, renderers[0].Full });
                }
                preview.Clear(); await Settle(window); Assert(main.Source is null, "Viewer late pixels after document clear");
            }
            finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; }
        }
        await Editor(window, worker, root, format, image, copies, logs);
        Assert(Hash(source) == original, "Source modified"); Receipts.Add(new { Format = format, Phase = "closed-source-immutable", Sha256 = original });
    }
    static async Task EditorRetryFixture(Window window, string worker, string root, ILoggerFactory logs)
    {
        string archive = Path.Combine(root, "archive"), source = Path.Combine(archive, "0000", "00000010.tif"); Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        Assembly.Load("WorkerProof").GetType("Fixtures", true)!.GetMethod("VisibleWang", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [source]); RepeatTiff(source, 8);
        var at = new DateTime(2026, 10, 1); var image = new DocumentImageMetadata(10, 1, at, 1, at, 1, 1, at, 1, "TIF", 8, new FileInfo(source).Length, null, "");
        string original = Hash(source); await Editor(window, worker, root, "TIF", image, new Copies(archive), logs, true);
        Assert(Hash(source) == original, "B53 source modified"); Receipts.Add(new { Phase = "B53-source-immutable", Sha256 = original });
    }
    static async Task Editor(Window window, string worker, string root, string format, DocumentImageMetadata image, Copies copies, ILoggerFactory logs, bool retryOnly = false)
    {
        var fixtureType = typeof(DocView.Tests.DocumentEditorViewModelTests).Assembly.GetType("DocView.Tests.EditingFixture", true)!;
        var fixture = Activator.CreateInstance(fixtureType, Fields, null, [null], null)!;
        ((SimulatedDocumentContent)Field(fixture, "Content")).Set(new(1, 10, false, [image]));
        var old = (DocumentEditingSessionFactory)Field(fixture, "Factory");
        var access = (DocumentEditingAccessService)typeof(DocumentEditingSessionFactory).GetFields(Fields).Single(f => f.FieldType == typeof(DocumentEditingAccessService)).GetValue(old)!;
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "editor-owned"), worker, copies, logs.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
        var renderer = new EditingRenderer(provider, new Overlay(provider, format));
        var factory = new DocumentEditingSessionFactory(access, provider, renderer, provider, (IEditingAnnotationAuthorReader)fixture, logs.CreateLogger<DocumentEditingSessionFactory>(), logs.CreateLogger<DocumentEditingSession>());
        await using var registry = new DocumentEditingOwnerRegistry(factory, logs.CreateLogger<DocumentEditingOwnerRegistry>());
        await using var host = new DocumentEditingHostService(registry, new Discard(), logs.CreateLogger<DocumentEditingHostService>());
        await using var editor = new DocumentEditorViewModel(await host.AcquireAsync(new((DocumentReadContext)Field(fixture, "Origin"), image), token), logs.CreateLogger<DocumentEditorViewModel>());
        var type = Wpf("DocumentEditorSurface"); var surface = (FrameworkElement)type.GetConstructors(Fields).Single().Invoke([editor, logs, null, null, null, null, null, null, null, null, null]);
        window.Content = surface;
        try
        {
            var main = (Image)Field(Field(surface, "page"), "image");
            await Until(window, () => editor.CanEdit && main.Source is BitmapSource && editor.VisibleThumbnails.Count > 0 && editor.VisibleThumbnails.Where(r => r.IsIncluded).All(r => r.Frame is not null));
            if (retryOnly)
            {
                Guid failed = editor.Pages[0].Id, healthy = editor.Pages[1].Id;
                renderer.RefuseSourcePage = 0;
                await editor.SetThumbnailViewportAsync([failed, healthy], token, true); await Settle(window);
                Assert(renderer.FailureCalls == 1, "Initial controlled refusal was not singular");
                var healthyFrame = editor.VisibleThumbnails.Single(r => r.Page == healthy).Frame; Assert(healthyFrame is not null, "Healthy sibling missing");
                long executions = editor.ThumbnailExecuteCount; int decodes = renderer.Thumbnails;
                for (int i = 0; i < 50; i++)
                {
                    window.Height += i % 2 == 0 ? 1 : -1; window.Activate(); System.Windows.Input.Keyboard.Focus(window);
                    await editor.SetThumbnailViewportAsync([failed, healthy], token); await Settle(window);
                    Assert(ReferenceEquals(healthyFrame, editor.VisibleThumbnails.Single(r => r.Page == healthy).Frame), "Geometry replaced healthy sibling");
                }
                Assert(editor.ThumbnailExecuteCount == executions && renderer.Thumbnails == decodes, "Unchanged demand retried editor thumbnail");
                await editor.SetThumbnailViewportAsync([healthy], token); await editor.SetThumbnailViewportAsync([failed, healthy], token);
                editor.SetAnnotationView(new(EditingAnnotationViewMode.Hidden)); await Settle(window); await editor.SetThumbnailViewportAsync([failed, healthy], token);
                Assert(renderer.FailureCalls == 1, "Scroll/filter cleared terminal error");
                Assert(editor.VisibleThumbnails.Single(r => r.Page == failed).Error.Length > 0, "Failure disappeared after scroll/filter");
                await editor.SetThumbnailViewportAsync([failed, healthy], token, true); await Settle(window);
                Assert(renderer.FailureCalls == 2, "Explicit refresh did not permit exactly one failure attempt");
                renderer.RefuseSourcePage = null;
                editor.SetSelection([failed], failed); await editor.RotateClockwiseCommand.ExecuteAsync(); await Settle(window);
                await editor.SetThumbnailViewportAsync([failed, healthy], token); await Settle(window);
                Assert(editor.VisibleThumbnails.Single(r => r.Page == failed).Frame is not null, "New physical identity did not recover");
                Receipts.Add(new { Route = "ACTUAL_EDITOR", Phase = "B53-terminal-admission", ControlledPostDecodeRefusal = true,
                    NativeWorkerActuallyUsed = true, FirstFailedAttempts = 1, GeometryAlternations = 50, AdditionalExecuteUnchanged = 0,
                    AdditionalDecodeUnchanged = 0, ScrollAndFilterExtraFailedAttempts = 0, ExplicitRefreshAttempts = 1,
                    HealthyBitmapRetained = true, NewPhysicalIdentityRecovered = true, Suppressed = editor.ThumbnailRetrySuppressedCount });
                return;
            }
            CheckLayers((BitmapSource)main.Source!, true, format);
            foreach (var row in editor.VisibleThumbnails) CheckLayers(Bitmap(row.Frame!), false, format);
            var stableRows = editor.VisibleThumbnails.ToDictionary(r => r.Page); var stable = Snapshot(surface, "Editor.Thumbnail"); int thumbs = renderer.Thumbnails;
            Assert(stable.Count > 0, "Actual editor thumbnail images were not inspected");
            window.Width += 8; window.Height += 8; var lane = (ListBox)Field(surface, "thumbnails"); lane.Width = lane.ActualWidth + 8;
            await Settle(window); Assert(renderer.Thumbnails == thumbs, "Editor resize decoded unchanged thumbnails");
            foreach (var row in editor.VisibleThumbnails) if (stableRows.TryGetValue(row.Page, out var prior)) Assert(ReferenceEquals(row, prior), "Editor replaced row");
            SameBitmaps(stable, Snapshot(surface, "Editor.Thumbnail"));
            editor.SetAnnotationView(new(EditingAnnotationViewMode.Hidden)); await Until(window, () => editor.CanEdit && main.Source is BitmapSource && !editor.IsLoadingThumbnails); await Settle(window);
            Assert(renderer.Thumbnails == thumbs, "Layer filter decoded thumbnails");
            editor.SetAnnotationView(new()); await Settle(window); Assert(renderer.Thumbnails == thumbs, "Restored layers decoded thumbnails");
            CheckLayers((BitmapSource)main.Source!, true, format);
            var active = editor.ActivePage!;
            var mark = new EditingAnnotation(Guid.NewGuid(), null, EditingAnnotationKind.Frame, new(10, 10, 8, 8),
                Style: new(0xFF0000FF, 0xFF0000FF, 2), CanEdit: true);
            await editor.AddAnnotationCommand.ExecuteAsync(new EditorAnnotationIntent(active.Id, editor.State!.Graph.Revision, mark));
            await Settle(window); Assert(editor.VisibleAnnotations.Any(a => a.Id == mark.Id), "Draft annotation was not applied");
            Assert(renderer.Thumbnails == thumbs, "Draft annotation edit regenerated base thumbnails");
            Receipts.Add(new { Route = "ACTUAL_EDITOR", Format = format, Phase = "layers-resize-filter", ThumbnailCalls = thumbs, AdditionalThumbnailCalls = renderer.Thumbnails - thumbs,
                StableRows = stableRows.Count, StableBitmapReferences = stable.Count, ThumbnailComposition = renderer.ThumbnailCompositions, FullCompositions = renderer.Overlay.Calls });
            if (image.Pages > 1)
            {
                lane.ScrollIntoView(editor.Pages[^1]); await Until(window, () => editor.VisibleThumbnails.Any(r => r.Page == editor.Pages[^1].Id && r.Frame is not null));
                lane.ScrollIntoView(editor.Pages[0]); await Until(window, () => editor.VisibleThumbnails.Any(r => r.Page == editor.Pages[0].Id && r.Frame is not null));
                editor.SetSelection([editor.Pages[0].Id], editor.Pages[0].Id); await Settle(window);
                var otherFrames = editor.VisibleThumbnails.Where(r => r.Page != editor.Pages[0].Id).ToDictionary(r => r.Page, r => r.Frame);
                int before = renderer.Thumbnails; await editor.RotateClockwiseCommand.ExecuteAsync(); await Settle(window);
                Assert(renderer.Thumbnails == before + 1, "Physical rotation did not regenerate exactly one thumbnail");
                foreach (var row in editor.VisibleThumbnails) if (otherFrames.TryGetValue(row.Page, out var frame)) Assert(ReferenceEquals(row.Frame, frame), "Rotation replaced unrelated frame");
                await editor.UndoCommand.ExecuteAsync(); await Settle(window);
                Receipts.Add(new { Route = "ACTUAL_EDITOR", Format = format, Phase = "real-scroll-physical-rotation-undo", OnlyChangedThumbnail = true, renderer.Thumbnails });
                int croppedBefore = renderer.Thumbnails;
                var crop = editor.CaptureCropIntent(new(0, 0, 60, 90)); await editor.CropCommand.ExecuteAsync(crop); await Settle(window);
                Assert(renderer.Thumbnails == croppedBefore + 1, "Crop did not update exactly one base thumbnail");
                await editor.UndoCommand.ExecuteAsync(); await Settle(window);
                Guid excluded = editor.ActivePage!.Id; await editor.DeleteCommand.ExecuteAsync(); await Settle(window);
                var excludedRow = editor.VisibleThumbnails.Single(r => r.Page == excluded);
                Assert(!excludedRow.IsIncluded && excludedRow.Frame is null, "Excluded row retains pixels or stale metadata");
                editor.SetSelection([excluded], excluded); Assert(editor.RestoreCommand.CanExecute(null), "Excluded row is not selected for restore");
                await editor.RestoreCommand.ExecuteAsync(); await Settle(window);
                var restored = editor.VisibleThumbnails.Single(r => r.Page == excluded);
                Assert(restored.Frame is not null, "Restored row has no base pixels: " + restored.Error + "; included " + restored.IsIncluded + "; loading " + editor.IsLoadingThumbnails + "; canEdit " + editor.CanEdit);
                int beforeRefresh = renderer.Thumbnails; int needed = editor.VisibleThumbnails.Count(r => r.IsIncluded);
                await editor.SetThumbnailViewportAsync(editor.VisibleThumbnails.Select(r => r.Page).ToArray(), token, true); await Settle(window);
                Assert(renderer.Thumbnails == beforeRefresh + needed, "Explicit refresh did not decode each requested base page once");
                Receipts.Add(new { Route = "ACTUAL_EDITOR", Format = format, Phase = "crop-exclude-restore-explicit-refresh", OnlyCroppedThumbnail = true, ExcludedMetadataOnly = true, ExplicitRefreshDecodes = needed });
            }
        }
        catch (Exception error) { Receipts.Add(new { Route = "ACTUAL_EDITOR", Format = format, ProbeFailure = error.ToString() }); throw; }
        finally
        {
            await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null;
            while (editor.IsDirty && editor.UndoCommand.CanExecute(null)) { await editor.UndoCommand.ExecuteAsync(); await Settle(window); }
        }
        int closedCalls = renderer.Thumbnails; await Settle(window); Assert(renderer.Thumbnails == closedCalls, "Editor requested after surface close");
    }
    static void RepeatTiff(string path, int count)
    {
        byte[] single = File.ReadAllBytes(path); int length = single.Length - 8; byte[] result = new byte[8 + length * count]; single.AsSpan(0, 8).CopyTo(result);
        for (int p = 0; p < count; p++)
        {
            int offset = 8 + p * length; single.AsSpan(8).CopyTo(result.AsSpan(offset)); int entries = BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(offset));
            for (int i = 0; i < entries; i++) { var entry = result.AsSpan(offset + 2 + 12 * i, 12); ushort tag = BinaryPrimitives.ReadUInt16LittleEndian(entry); if (tag is 258 or 273 or 282 or 283 or 32932) BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]) + (uint)(p * length)); }
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(offset + 2 + entries * 12), p == count - 1 ? 0u : (uint)(offset + length));
        }
        File.WriteAllBytes(path, result);
    }
    static async Task Until(Window window, Func<bool> condition) { for (int i = 0; i < 500; i++) { token.ThrowIfCancellationRequested(); window.UpdateLayout(); if (condition()) return; await Task.Delay(40, token); } throw new TimeoutException("Actual WPF condition not settled"); }
    static async Task Settle(Window window) { for (int i = 0; i < 20; i++) { token.ThrowIfCancellationRequested(); await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Background); await Task.Delay(50, token); } }
    static object Field(object owner, string name) => owner.GetType().GetField(name, Fields)!.GetValue(owner)!;
    static Type Wpf(string name) => typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly.GetType("DocView.Presentation.Wpf." + name, true)!;
    static List<Image> Images(DependencyObject root, string prefix)
    {
        var found = new List<Image>(); for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is Image image && AutomationProperties.GetAutomationId(image).StartsWith(prefix, StringComparison.Ordinal)) found.Add(image); found.AddRange(Images(child, prefix)); } return found;
    }
    static Dictionary<string, BitmapSource> Snapshot(DependencyObject root, string prefix)
    {
        var result = new Dictionary<string, BitmapSource>();
        void Visit(DependencyObject node, string id)
        {
            if (node is FrameworkElement fe && AutomationProperties.GetAutomationId(fe).StartsWith(prefix, StringComparison.Ordinal)) id = AutomationProperties.GetAutomationId(fe);
            if (node is Image { Source: BitmapSource bitmap } && id.Length > 0) result[id] = bitmap;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Visit(VisualTreeHelper.GetChild(node, i), id);
        }
        Visit(root, ""); return result;
    }
    static void SameBitmaps(Dictionary<string, BitmapSource> before, Dictionary<string, BitmapSource> after) { foreach (var pair in before) if (after.TryGetValue(pair.Key, out var current)) Assert(ReferenceEquals(pair.Value, current), "Bitmap replacement " + pair.Key); }
    static BitmapSource Bitmap(PageFrame frame) { var b = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4); b.Freeze(); return b; }
    static void CheckLayers(BitmapSource bitmap, bool full, string format)
    {
        Assert(bitmap.IsFrozen, "Published bitmap is not frozen"); var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        byte[] At(double x, double y) => pixels.AsSpan(((int)(y * bitmap.PixelHeight) * bitmap.PixelWidth + (int)(x * bitmap.PixelWidth)) * 4, 4).ToArray();
        if (format == "TIF")
        {
            Assert(At(22.5 / 64, 28.5 / 96).SequenceEqual(full ? new byte[] { 0, 0, 255, 255 } : new byte[] { 96, 96, 96, 255 }), "Wang layer mismatch");
            Assert(At(2.5 / 64, 2.5 / 96).SequenceEqual(new byte[] { 0, 0, 0, 255 }), "Baked TIFF mark missing");
            Assert(At(50.5 / 64, 74.5 / 96).SequenceEqual(full ? new byte[] { 0, 255, 0, 255 } : new byte[] { 96, 96, 96, 255 }), "Stamp layer mismatch: " + string.Join(',', At(50.5 / 64, 74.5 / 96)) + " dimensions " + bitmap.PixelWidth + "x" + bitmap.PixelHeight);
        }
        else
        {
            Assert(At(.45, .55).SequenceEqual(full ? new byte[] { 0, 0, 255, 255 } : new byte[] { 255, 255, 255, 255 }), "PDF annotation mismatch");
            Assert(At(.03, .97).SequenceEqual(new byte[] { 0, 0, 0, 255 }), "Baked PDF mark missing");
            Assert(At(.80, .80).SequenceEqual(full ? new byte[] { 0, 255, 0, 255 } : new byte[] { 255, 255, 255, 255 }), "PDF stamp mismatch");
        }
    }
    static void Assert(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    sealed class Copies(string root) : IArchiveLocationProvider { public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int document, int image, CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Controlled B52", root, true)]); } }
    sealed class Discard : IEditingDraftInteraction { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview r, CancellationToken ct) => Task.FromResult(EditingDraftChoice.Discard); }
    sealed class CountingRenderer(ProcessPageRenderer inner) : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        internal int Full, Thumbnails;
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken ct) { Full++; return inner.RenderAsync(image, page, width, height, rotation, ct); }
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken ct) { Thumbnails++; return inner.RenderThumbnailAsync(image, page, width, height, rotation, ct); }
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
    sealed class EditingRenderer(ProcessEditingArtifactProvider inner, Overlay overlay) : IEditingArtifactRenderer, IEditingThumbnailArtifactRenderer, IEditingArtifactCacheValidator
    {
        internal int? RefuseSourcePage; internal int FailureCalls;
        internal int Thumbnails; internal int ThumbnailCompositions => overlay.ThumbnailCalls; internal Overlay Overlay => overlay;
        public async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view, int width, int height, CancellationToken ct)
        {
            var frame = await inner.RenderAsync(source, page, annotations, view, width, height, ct); return await overlay.Compose(frame, ct);
        }
        public async Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int width, int height, CancellationToken ct)
        {
            Thumbnails++; var frame = await inner.RenderThumbnailAsync(source, page, width, height, ct);
            if (RefuseSourcePage == page.SourcePageIndex) { FailureCalls++; throw new ThumbnailRenderException("PageRange", null, "Controlled post-decode refusal"); }
            return frame;
        }
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken ct) => inner.IsCacheSourceCurrentAsync(source, ct);
    }
    sealed class Overlay(ProcessEditingArtifactProvider provider, string format) : IDocumentPageOverlayComposer
    {
        internal int Calls, ThumbnailCalls;
        public Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata expected, int page, int turns, int stored, PageFrame frame, CancellationToken ct) => Compose(frame, ct);
        internal async Task<PageFrame> Compose(PageFrame frame, CancellationToken ct)
        {
            Calls++; if (frame.Purpose == PageRenderPurpose.Thumbnail) ThumbnailCalls++; Assert(frame.Purpose == PageRenderPurpose.Page, "Thumbnail reached stamp composition");
            byte[] pixels = Enumerable.Repeat((byte)255, 8 * 6 * 4).ToArray();
            for (int y = 1; y < 5; y++) for (int x = 1; x < 7; x++) { int i = (y * 8 + x) * 4; pixels[i] = 0; pixels[i + 2] = 0; }
            var bitmap = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgra32, null, pixels, 32); var encoder = new BmpBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = new MemoryStream(); encoder.Save(stream);
            async IAsyncEnumerable<EncodedStampLayer> Layers() { await Task.CompletedTask; yield return new(new(format == "TIF" ? 48 : 76, format == "TIF" ? 72 : 77, 0, 0), false, stream.ToArray()); }
            int nativeWidth = format == "TIF" ? 64 : 100, nativeHeight = format == "TIF" ? 96 : 100;
            return await provider.ComposeStampsAsync(frame, new(nativeWidth, nativeHeight, 96, 96), new((double)frame.Width / nativeWidth, 0, 0, (double)frame.Height / nativeHeight, 0, 0), 1, Layers(), ct);
        }
    }
}
