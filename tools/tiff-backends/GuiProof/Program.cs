using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.ImagingFixtures;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_FRAMEWORK_CLOSE_PROOF") == "1")
            return FrameworkCloseProof.Run(args[0]);
        if (Environment.GetEnvironmentVariable("DOCVIEW_PATH_DIALOG_PROOF") == "1")
            return PathDialogProof.Run(args[0]);
        if (args.Length is not (4 or 5)) return 2;
        string root = Path.GetFullPath(args[0]), worker = Path.GetFullPath(args[1]);
        // Explicit stand evidence destination survives TEMP housekeeping; only the owned
        // agent-A invocation prefix is accepted, alongside the ordinary TEMP root.
        bool ownedArtifacts = root.StartsWith(@"C:\docView_migration\artifacts\DocView-A-NativeTiff-", StringComparison.OrdinalIgnoreCase)
            && System.Text.RegularExpressions.Regex.IsMatch(root, @"\\DocView-A-NativeTiff-[a-f0-9]{32}\\");
        if (Hash(worker) != args[2] || !ownedArtifacts && !root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return 3;
        ExistingFixture? fixture = args.Length == 5 ? JsonSerializer.Deserialize<ExistingFixture>(File.ReadAllText(args[4])) : null;
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Width = 190, Height = 600, Title = "DocView owned real TIFF worker correctness" };
        int code = 1; var checks = new List<string>(); string? failure = null;
        window.Loaded += async (_, _) =>
        {
            try { await Check(window, root, worker, checks, fixture, args[3]); code = 0; }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                if (Environment.GetEnvironmentVariable("DOCVIEW_RESIZE_CANCEL_SEQUENCE_PROOF") == "1")
                    File.WriteAllText(Path.Combine(root, "r44-resize-sequences.json"), JsonSerializer.Serialize(new
                    { WpfRuntime = typeof(GridSplitter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                        PhysicalInput = false, Receipts = ResizeCancellationProof.Receipts }));
                File.WriteAllText(Path.Combine(root, "gui-correctness.json"), JsonSerializer.Serialize(new { Success = code == 0, Failure = failure,
                    BackendRequested = args[3], WorkerSha256 = Hash(worker), Checks = checks, RealWorker = true, ActualWpf = true,
                    Corpus = fixture?.Name ?? "16 small generated codec regression pages; not the existing benchmark corpus",
                    ActualDocument119 = fixture?.ActualDocument119 ?? false, ExistingReadOnlyFixture = fixture is not null,
                    Pages = fixture?.Pages ?? 16, SourceSha256 = fixture?.Sha256, SimulatedMetadataAndAuthorization = true, Sql = false }));
                window.Close(); application.Shutdown(code);
            }
        };
        application.Run(window); return code;
    }
    private static async Task Check(Window window, string root, string worker, List<string> checks, ExistingFixture? existing, string backend)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(100)); var token = deadline.Token;
        await using var publicationLogger = new PublicationReceiptLogger(root);
        await using var memory = new OwnedMemorySampler(root);
        await VerifyWorkerIdentity(worker, root, backend, token); checks.Add("ActualWorkerCompiledBackendIdentityVerified");
        int pages = existing?.Pages ?? 16, imageId = existing?.ImageId ?? 10;
        string archive = existing?.ArchiveRoot ?? Path.Combine(root, "archive");
        if (existing is null) Directory.CreateDirectory(Path.Combine(archive, "0000"));
        string format = existing?.Format ?? "TIF";
        if (format is not ("TIF" or "PDF")) throw new InvalidOperationException("UnsupportedExistingFixtureFormat");
        string source = ArchiveImagePath.Resolve(archive, imageId, format);
        if (existing is null) FixtureCorpus.WriteTiff(source, 64, 96, pages);
        string original = Hash(source);
        if (existing is not null && (pages < 2 || original != existing.Sha256)) throw new InvalidOperationException("ExistingFixtureMismatch");
        var at = new DateTime(2026, 10, 1);
        var image = new DocumentImageMetadata(imageId, 1, at, 1, at, 1, 1, at, 1, format, pages, new FileInfo(source).Length, null, "");
        if (format == "TIF" && Environment.GetEnvironmentVariable("DOCVIEW_SESSION_LIFECYCLE_PROOF") == "1")
            await SessionCancellationProof.CheckAsync(worker, source, pages, checks, token);
        var store = new SimulatedDocumentContent((_, _, ct) => { ct.ThrowIfCancellationRequested(); return Task.FromResult(true); });
        store.Set(new(1, imageId, false, [image])); var locations = new Copies(archive);
        await using var renderer = new ProcessPageRenderer(worker, NullLogger<ProcessPageRenderer>.Instance, 1251);
        var catalog = new DocumentContentCatalog(store, locations, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var preview = new PreviewViewModel(catalog);
        await preview.SelectContextAsync(new WorkDocumentContext(new(1)), new(1, "Synthetic codec regression", "Type", "1", null, "", 0, imageId, default, default));
        var laneType = typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly.GetType("DocView.Presentation.Wpf.ThumbnailLane", true)!;
        var lane = (FrameworkElement)Activator.CreateInstance(laneType, BindingFlags.NonPublic | BindingFlags.Instance, null, [preview, NullLogger.Instance], null)!;
        window.Content = lane; laneType.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(lane, null);
        try
        {
            await Ready(() => preview.Thumbnails?.Visible.Count > 0 && preview.Thumbnails.Visible.All(row => row.Frame is not null));
            checks.Add(format == "PDF" ? "MainViewportRealPdfFrames" : "MainViewportRealTiffFrames"); var scroller = Find<ScrollViewer>(lane)!;
            scroller.ScrollToEnd(); await Layout();
            await Ready(() => preview.Thumbnails!.Visible.Any(row => row.PageIndex == pages - 1 && row.Frame is not null));
            checks.Add("MainScrollBeyondEightAndLastPage");
            window.Width = 570; scroller.ScrollToTop(); await Layout();
            await Ready(() => preview.Thumbnails!.Visible.Count >= Math.Min(pages, 9) && preview.Thumbnails.Visible.All(row => row.Frame is not null));
            var list = Find<ListBox>(lane)!;
            var containers = preview.Thumbnails!.Visible.Select(row => list.ItemContainerGenerator.ContainerFromIndex(row.PageIndex)).OfType<FrameworkElement>();
            if (!containers.GroupBy(row => Math.Round(row.TranslatePoint(new Point(), list).Y)).Any(group => group.Count() > 1)) throw new InvalidOperationException("NoGrid");
            checks.Add("MainWidthGrid");
            for (int index = 0; index < 12; index++) { if (index % 2 == 0) scroller.ScrollToEnd(); else scroller.ScrollToTop(); }
            scroller.ScrollToEnd(); await Ready(() => preview.Thumbnails!.Visible.Any(row => row.PageIndex == pages - 1 && row.Frame is not null));
            await preview.GoToPageAsync(Math.Min(pages, 12).ToString()); await Ready(() => preview.Frame is not null);
            checks.Add("MainRapidScrollAndFullPage");
        }
        finally { await ((IAsyncDisposable)lane).DisposeAsync(); window.Content = null; }

        if (Environment.GetEnvironmentVariable("DOCVIEW_THUMBNAIL_PRESENTATION_PROOF") == "1")
            await ThumbnailPresentationProof.CheckAsync(window, preview, root, checks, token);

        if (Environment.GetEnvironmentVariable("DOCVIEW_QUALITY_DETAIL_PROOF") == "1")
            await MainDetailQualityProof.CheckAsync(window, preview, source, format, checks, token, publicationLogger);

        var fixtureType = typeof(DocView.Tests.DocumentEditorViewModelTests).Assembly.GetType("DocView.Tests.EditingFixture", true)!;
        var fixture = Activator.CreateInstance(fixtureType, BindingFlags.NonPublic | BindingFlags.Instance, null, [null], null)!;
        object Field(string name) => fixtureType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(fixture)!;
        ((SimulatedDocumentContent)Field("Content")).Set(new(1, imageId, false, [image]));
        var oldFactory = (DocumentEditingSessionFactory)Field("Factory");
        var access = (DocumentEditingAccessService)typeof(DocumentEditingSessionFactory).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(field => field.FieldType == typeof(DocumentEditingAccessService)).GetValue(oldFactory)!;
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "editing"), worker, locations, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        var factory = new DocumentEditingSessionFactory(access, provider, provider, provider, (IEditingAnnotationAuthorReader)fixture,
            NullLogger<DocumentEditingSessionFactory>.Instance, NullLogger<DocumentEditingSession>.Instance);
        await using var registry = new DocumentEditingOwnerRegistry(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        await using var host = new DocumentEditingHostService(registry, new Discard(), NullLogger<DocumentEditingHostService>.Instance);
        var lease = await host.AcquireAsync(new((DocumentReadContext)Field("Origin"), image), token);
        await using var editor = new DocumentEditorViewModel(lease, NullLogger<DocumentEditorViewModel>.Instance);
        var editorType = laneType.Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorSurface", true)!;
        int outputCalls = 0;
        Func<DocumentEditorViewModel, bool, CancellationToken, Task> outputProbe = (_, _, _) => { outputCalls++; return Task.CompletedTask; };
        var surface = (FrameworkElement)editorType.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
            .Invoke([editor, publicationLogger, null, null, null, outputProbe, outputProbe, outputProbe, outputProbe, null, null]);
        window.Width = 1050; window.Content = surface;
        try
        {
            await Ready(() => editor.CanEdit && editor.VisibleThumbnails.Count > 0 && editor.VisibleThumbnails.All(row => row.Frame is not null));
            checks.Add("EditorRealWorkerFrames");
            var column = (ColumnDefinition)editorType.GetField("thumbnailColumn", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
            column.Width = new(330); await Layout();
            await Ready(() => editor.VisibleThumbnails.Count >= 2 && editor.VisibleThumbnails.All(row => row.Frame is not null));
            var list = Find<ListBox>(surface)!; var first = editor.VisibleThumbnails[0].Frame;
            ThumbnailPresentationProof.AssertLegacyStyle(list);
            var editorTiles = editor.VisibleThumbnails.Select(row => list.ItemContainerGenerator.ContainerFromItem(editor.Pages.First(page => page.Id == row.Page))).OfType<FrameworkElement>();
            if (!editorTiles.GroupBy(row => Math.Round(row.TranslatePoint(new Point(), list).Y)).Any(group => group.Count() > 1)) throw new InvalidOperationException("EditorNoGrid");
            checks.Add("EditorLegacyThumbnailStyleAndWidthGrid");
            if (Environment.GetEnvironmentVariable("DOCVIEW_THUMBNAIL_PRESENTATION_PROOF") == "1")
            {
                var output = ThumbnailPresentationProof.Descendants(surface).OfType<FrameworkElement>().Single(element => System.Windows.Automation.AutomationProperties.GetAutomationId(element) == "Editor.OutputToolbar");
                if (ThumbnailPresentationProof.Descendants(output).OfType<Button>().Any(button => System.Windows.Automation.AutomationProperties.GetAutomationId(button) != "Editor.Apply")) throw new InvalidOperationException("AddedOutputTextButtonsRemain");
                var apply = ThumbnailPresentationProof.Descendants(output).OfType<Button>().Single();
                if (apply.Content is not string || apply.ActualWidth < 60) throw new InvalidOperationException("LegacyApplyTextClipped");
                var pageControl = (FrameworkElement)editorType.GetField("page", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
                pageControl.ContextMenu!.IsOpen = true; await Layout();
                foreach (string prefix in new[] { "Editor.Download", "Editor.NativeSave", "Editor.Mail", "Editor.Print" })
                {
                    var group = pageControl.ContextMenu.Items.OfType<MenuItem>().Single(item => System.Windows.Automation.AutomationProperties.GetAutomationId(item) == prefix + ".Menu");
                    var thumbnailGroup = list.ContextMenu!.Items.OfType<MenuItem>().Single(item => System.Windows.Automation.AutomationProperties.GetAutomationId(item) == prefix + ".Menu");
                    if (group.Icon is not Image || group.Items.Count != 2 || !ReferenceEquals(((MenuItem)group.Items[0]).Command, ((MenuItem)thumbnailGroup.Items[0]).Command)) throw new InvalidOperationException("OutputMenuCommandsLost:" + prefix);
                }
                pageControl.ContextMenu.IsOpen = false;
                if (outputCalls != 0) throw new InvalidOperationException("OutputInvokedDuringLayout");
                checks.Add("EditorLegacyParameterToolbarAndGuardedOutputMenus");
                ThumbnailPresentationProof.Capture(surface, Path.Combine(root, "editor-thumbnail-grid.png"));
                column.Width = new(150); await Layout();
                await Ready(() => editor.VisibleThumbnails.Count > 0 && editor.VisibleThumbnails.All(row => row.Frame is not null));
                column.Width = new(330); await Layout();
                await Ready(() => editor.VisibleThumbnails.Count >= 2 && editor.VisibleThumbnails.All(row => row.Frame is not null));
                first = editor.VisibleThumbnails[0].Frame;
                checks.Add("EditorThumbnailNarrowWideReflow");
            }
            list.SelectedItem = list.Items[1];
            await Ready(() => editor.ActivePage?.Id == editor.Pages[1].Id && editor.VisibleThumbnails.All(row => row.Frame is not null));
            if (!ReferenceEquals(first, editor.VisibleThumbnails[0].Frame)) throw new InvalidOperationException("UnrelatedThumbnailRebuilt");
            checks.Add("EditorSelectionRetainsOtherThumbnail");
            editor.RotateClockwiseCommand.Execute(null); await editor.RotateClockwiseCommand.ExecutionTask;
            await Ready(() => editor.VisibleThumbnails.All(row => row.Frame is not null));
            if (!ReferenceEquals(first, editor.VisibleThumbnails[0].Frame)) throw new InvalidOperationException("EditRebuiltOtherThumbnail");
            editor.UndoCommand.Execute(null); await editor.UndoCommand.ExecutionTask;
            editor.ZoomInCommand.Execute(null); await editor.ZoomInCommand.ExecutionTask;
            await editor.LoadActivePageAsync(768, 768, token);
            checks.Add("EditorRotateUndoZoomRetainsOtherPage");
            if (Environment.GetEnvironmentVariable("DOCVIEW_QUALITY_DETAIL_PROOF") == "1")
                await DetailQualityProof.CheckAsync(editor, surface, source, format, checks, token);
            if (Environment.GetEnvironmentVariable("DOCVIEW_CORRECTIONS_RESIZE_PROOF") == "1")
                await PhysicalResizeProof.CheckAsync(window, surface, column, checks);
            if (Environment.GetEnvironmentVariable("DOCVIEW_RESIZE_CANCEL_SEQUENCE_PROOF") == "1")
            {
                await ResizeCancellationProof.SurfaceAsync(window, surface, column, checks, "Editor", () => editor.ActivePage?.Id, () => (editor.DetailGeneration, editor.Frame));
                await ResizeCancellationProof.LifecycleAsync(checks);
            }
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; }
        if (Environment.GetEnvironmentVariable("DOCVIEW_DETAIL_PUBLICATION_DIAGNOSTICS") == "1")
        { await publicationLogger.VerifyAndSaveAsync(); checks.Add("ActualMainAndEditorPublicationReceiptsSurviveProtectedLogger"); }
        if (Hash(source) != original) throw new InvalidOperationException("SourceChanged");
        checks.Add("ReadOnlySourcePreservedAndOwnedClose");
        async Task Ready(Func<bool> ready) { while (!ready()) { token.ThrowIfCancellationRequested(); await Task.Delay(50, token); } await Layout(); }
        async Task Layout() { await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.Loaded); await Task.Delay(100, token); }
    }
    private sealed record ExistingFixture(string ArchiveRoot, int ImageId, int Pages, string Sha256, string Name, bool ActualDocument119, string Format = "TIF");
    private sealed class Copies(string root) : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int document, int image, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Owned fixture", root, true)]); }
    }
    private sealed class Discard : IEditingDraftInteraction
    { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard); }
    private static string Hash(string path) { using var source = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(source)); }
    private static async Task VerifyWorkerIdentity(string worker, string root, string backend, CancellationToken token)
    {
        using var process = new System.Diagnostics.Process { StartInfo = new(worker, "--tiff-backend-v1-stdio")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        if (!process.Start()) throw new InvalidOperationException("IdentityWorkerNotStarted");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            byte[] prefix = new byte[4]; await process.StandardOutput.BaseStream.ReadExactlyAsync(prefix, deadline.Token);
            int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > 32768) throw new InvalidOperationException("WorkerIdentityUnbounded");
            byte[] json = new byte[length]; await process.StandardOutput.BaseStream.ReadExactlyAsync(json, deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            using var identity = JsonDocument.Parse(json);
            if (process.ExitCode != 0 || identity.RootElement.GetProperty("Backend").GetString() != backend)
                throw new InvalidOperationException("ActualWorkerBackendMismatch");
            File.WriteAllBytes(Path.Combine(root, "actual-worker-backend.json"), json);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
        }
    }
    private static T? Find<T>(DependencyObject root) where T : DependencyObject => Descendants<T>(root).FirstOrDefault();
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    { if (root is T own) yield return own; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(root, i))) yield return child; }
}
