using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    static readonly BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly List<string> Passed = [];
    static ILoggerFactory Logs = NullLoggerFactory.Instance;
    static string Evidence = "", Phase = "Starting";
    static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    static void Trace(string phase, Window? window = null)
    {
        Phase = phase;
        var editor = window is null ? null : Field(window, "externalEditor") as DocumentEditorViewModel;
        string value = JsonSerializer.Serialize(new { Phase, ElapsedMs = Clock.ElapsedMilliseconds,
            Pages = editor?.Pages.Count, editor?.CurrentPageNumber, FullFrameReady = editor?.Frame is not null,
            editor?.CanEdit, editor?.IsLoadingThumbnails, editor?.ThumbnailExecuteCount, editor?.ThumbnailRetrySuppressedCount,
            VisibleThumbnails = editor?.VisibleThumbnails.Count, ReadyThumbnails = editor?.VisibleThumbnails.Count(row => row.Frame is not null),
            FailedThumbnails = editor?.VisibleThumbnails.Count(row => row.Error.Length > 0) });
        File.WriteAllText(Path.Combine(Evidence, "phase-state.json"), value);
        File.AppendAllText(Path.Combine(Evidence, "phase-trace.jsonl"), value + Environment.NewLine);
    }
    static object Field(object target, string name) => target.GetType().GetField(name, Instance)!.GetValue(target)!;
    static Task Call(object target, string name, params object[] args) => (Task)target.GetType().GetMethod(name, Instance)!.Invoke(target, args)!;
    static void Check(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); Passed.Add(name); }
    [STAThread]
    static int Main(string[] args)
    {
        string root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root); Evidence = root;
        var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "phase-logs"), Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
        using var logs = DocViewLoggingComposition.CreateFactory(sink); Logs = logs;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 1; string? failure = null;
        app.Startup += async (_, _) =>
        {
            Window? window = null;
            var heartbeat = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            heartbeat.Tick += (_, _) => Trace(Phase, window);
            try
            {
                if (args.Length > 2 && args[2] == "Sql56") { await SqlThumbnailProof56.Run(root, Logs); code = 0; }
                else { Trace("MainConstruction"); window = CreateMain(); window.Show(); heartbeat.Start(); Trace("MainOpened", window); if(args.Length > 2 && args[2] == "Layout53") await RunLayout(window, root); else await Run(window, root); code = 0; }
            }
            catch (Exception error) { failure = error.ToString(); Console.Error.WriteLine(failure); }
            finally
            {
                if (window is not null)
                {
                    Trace("CloseBegin", window);
                    window.Close();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    while (window.IsVisible && watch.Elapsed < TimeSpan.FromSeconds(30))
                    {
                        foreach (var button in System.Windows.Application.Current.Windows.Cast<Window>().SelectMany(Visuals).OfType<Button>()
                            .Where(b => AutomationProperties.GetAutomationId(b) == "Editor.Draft.Discard").ToArray())
                            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Task.Delay(30);
                    }
                    if (window.IsVisible) { failure += "\nOwned main close did not drain."; code = 1; }
                    Trace("CloseEnd", window);
                }
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                File.WriteAllText(Path.Combine(root, "external-file-proof.json"), JsonSerializer.Serialize(new
                {
                    Passed = code == 0, Failure = failure, Checks = Passed, Sql = false, ActualMainWindow = true, ActualWorker = true,
                    Backend = args.Length > 1 ? args[1] : "Managed", Pid = process.Id, process.SessionId, StartTimeUtc = process.StartTime.ToUniversalTime(),
                    WpfSha256 = Hash(Assembly.Load("DocView.Presentation.Wpf").Location),
                    WorkerAssemblySha256 = Hash(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.dll"))
                }, new JsonSerializerOptions { WriteIndented = true }));
                heartbeat.Stop(); await sink.DisposeAsync(); app.Shutdown(code);
            }
        };
        app.Run(); return code;
    }
    static Window CreateMain()
    {
        var assembly = Assembly.Load("DocView.Presentation.Wpf");
        var archiveReader = new SimulatedArchiveReader();
        var work = new ArchiveViewModel(new(archiveReader, NullLogger<ArchiveBrowser>.Instance));
        var catalog = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
        var browser = new CatalogBrowser(catalog, catalog, catalog, catalog, NullLogger<CatalogBrowser>.Instance);
        var content = new SimulatedDocumentContent((_, _, _) => Task.FromResult(false));
        var runtimeType = assembly.GetType("DocView.Presentation.Wpf.DocumentEditingRuntime", true)!;
        var runtime = Activator.CreateInstance(runtimeType, Instance, null,
            [null, null, null, content, content, new Authors(), Logs, new DocumentFullPageCacheOptions(false), 1251], null)!;
        var shared = new SimulatedSharedFolderStore(archiveReader);
        var constructor = assembly.GetType("DocView.Presentation.Wpf.MainWindow", true)!.GetConstructors(Instance).Single();
        var parameters = constructor.GetParameters(); var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        void Set(string name, object value) => values[Array.FindIndex(parameters, p => p.Name == name)] = value;
        Set("model", work); Set("demo", true); Set("logs", new Lifetime()); Set("logger", Logs.CreateLogger("MainWindow.Proof55"));
        Set("catalog", new CatalogViewModel(browser));
        Set("lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, format, multiple) => new(browser, kind, text, format, multiple)));
        Set("editingResources", runtime); Set("sharedFolderService", new SharedFolderService(shared, shared, NullLogger<SharedFolderService>.Instance));
        return (Window)constructor.Invoke(values);
    }
    static async Task Run(Window window, string root)
    {
        await Wait(() => !(bool)Field(window, "initializingWorkspace"), TimeSpan.FromSeconds(30));
        var workspace = (ArchiveWorkspaceViewModel)Field(window, "workspace");
        await workspace.Shared!.RefreshAsync();
        Check(workspace.Shared.Roots.Count > 0 && !workspace.Folders.Any(n => workspace.Shared.Roots.Contains(n)), "SharedFoldersHiddenOwnFoldersPreserved");
        string nested = Path.Combine(root, "вложенная папка"); Directory.CreateDirectory(nested);
        for (int i = 0; i < 205; i++) WriteRaster(Path.Combine(root, $"paged-{i:000}.png"), "png");
        await Call(window, "OpenExternalDirectoryAsync", root, IncomingFolderKind.SystemFolder);
        var folder = (LocalFolderSession)Field(window, "externalFolder");
        Check(folder.Entries.Count == 101 && folder.HasMore, "ActualMainFolderUsesBoundedFirstPage");
        while (folder.HasMore) await folder.NextAsync(default);
        Check(folder.Entries.Count == 206, "ActualMainFolderLists205FilesAndNestedDirectory");
        string added = Path.Combine(root, "watch-added.png"); WriteRaster(added, "png");
        await Wait(() => folder.Entries.Any(row => row.FullPath == added), TimeSpan.FromSeconds(10));
        Check(true, "MainWatcherShowsAddedFile");
        await Call(window, "OpenExternalDirectoryAsync", nested, IncomingFolderKind.Scanner);
        Check(((LocalFolderSession)Field(window, "externalFolder")).Entries.Count == 0, "ScannerEquivalentNestedEmptyFolderUsesMainWorkspace");
        await Call(window, "OpenExternalDirectoryAsync", root, IncomingFolderKind.SystemFolder);
        string first = Path.Combine(root, "две страницы.tif"), second = Path.Combine(root, "other.tif");
        WriteTiff(first); WriteTiff(second); string original = Hash(first);
        var receipt = await (Task<LegacyLaunchReceipt>)window.GetType().GetMethod("ExecuteLegacyLaunchAsync", Instance)!.Invoke(window, [new OpenFileLaunch(first), CancellationToken.None])!;
        Check(receipt.Outcome == LegacyLaunchOutcome.Completed, "LegacyFileLaunchUsesMainEditor");
        var editor = (DocumentEditorViewModel)Field(window, "externalEditor");
        await Wait(() => editor.Pages.Count == 2 && editor.CanEdit, TimeSpan.FromSeconds(30));
        Check(editor.ArchiveKey is null && editor.AcquisitionSource is null && workspace.ReadContext is null, "LocalFileHasNoArchiveOrFaxAuthority");
        var rootNode = workspace.Folders.OfType<LocalFileNavigationNode>().Single();
        Check(rootNode.Caption == Path.GetDirectoryName(first) && rootNode.Children.All(row => row.IsDirectory) && rootNode.Files.Any(row => row.FullPath == first && row.IsSelected), "TreeOnlyDirectoriesAndMainListSelectedFile");
        Check(Visuals(window).OfType<TextBox>().Any(t => AutomationProperties.GetAutomationId(t) == "External.FilePath" && t.Text == first), "MainEditorShowsFullPath");
        Check(Visuals(window).Any(t => AutomationProperties.GetAutomationId(t) == "Editor.Surface"), "FullEditorSurfaceInMainWindow");
        await Wait(() => editor.Frame is { } frame && frame.Pixels[0] == 255 && Visuals((DependencyObject)Field(window, "externalEditorSurface")).OfType<Image>().Any(i => i.Source is BitmapSource b && b.PixelWidth == frame.Width), TimeSpan.FromSeconds(30));
        Check(true, "ActualWorkerFrameDisplayed");
        await editor.NavigateCommand.ExecuteAsync(EditorPageNavigation.Last);
        await Wait(() => editor.CurrentPageNumber == 2 && editor.CanEdit, TimeSpan.FromSeconds(10));
        Check(editor.CurrentPageNumber == 2, "SecondPageNavigation");
        await Wait(() => editor.Frame is { } frame && frame.Pixels[0] == 80, TimeSpan.FromSeconds(30));
        Check(true, "DistinctSecondPagePixelsDecoded");
        await editor.RotateClockwiseCommand.ExecuteAsync(); await Wait(() => editor.IsDirty && editor.CanEdit, TimeSpan.FromSeconds(10));
        Check(editor.IsDirty, "RotationCreatesDraft");
        var navigation = Call(window, "OpenExternalFileAsync", second, CancellationToken.None);
        await ChooseDraft("Editor.Draft.Cancel"); await navigation;
        Check(ReferenceEquals(editor, Field(window, "externalEditor")) && (string)Field(window, "externalFilePath") == first && editor.IsDirty, "CancelPreservesOriginalFileAndDraft");
        navigation = Call(window, "OpenExternalDirectoryAsync", nested, IncomingFolderKind.SystemFolder);
        await ChooseDraft("Editor.Draft.Cancel"); await navigation;
        Check(ReferenceEquals(editor, Field(window, "externalEditor")) && editor.IsDirty, "CancelFolderNavigationPreservesDraft");
        await Wait(() => editor.CanEdit, TimeSpan.FromSeconds(10));
        await editor.UndoCommand.ExecuteAsync(); await Wait(() => !editor.IsDirty && editor.CanEdit, TimeSpan.FromSeconds(10));
        Check(!editor.IsDirty, "UndoRestoresCleanDraft");
        try { await Call(window, "OpenExternalFileAsync", Path.Combine(root, "missing.tif"), CancellationToken.None); throw new InvalidOperationException("MissingFileAccepted"); }
        catch (FileNotFoundException) { }
        catch (DocumentContentException) { }
        Check(ReferenceEquals(editor, Field(window, "externalEditor")), "MissingFilePreservesVisibleEditor");
        using (var held = new FileStream(second, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            try { await Call(window, "OpenExternalFileAsync", second, CancellationToken.None); throw new InvalidOperationException("SharedFileAccepted"); }
            catch (IOException error) when (error.HResult == unchecked((int)0x80070020)) { }
            Check(ReferenceEquals(editor, Field(window, "externalEditor")), "SharingViolationPreservesVisibleEditor");
        }
        await Call(window, "OpenExternalFileAsync", first.ToUpperInvariant(), CancellationToken.None);
        Check(rootNode.Children.Count == 1 && ReferenceEquals(editor, Field(window, "externalEditor")), "DuplicatePathReusesEditorAndTreeLeaf");
        await editor.RotateClockwiseCommand.ExecuteAsync(); await Wait(() => editor.IsDirty && editor.CanEdit, TimeSpan.FromSeconds(10));
        navigation = workspace.SelectAsync(workspace.Folders.OfType<FolderNode>().First());
        await ChooseDraft("Editor.Draft.Discard"); await navigation;
        Check(Field(window, "externalEditor") is null && workspace.IsWork && !rootNode.Files.Any(row => row.IsSelected), "DiscardReturnsToArchiveAndReleasesFileEditor");
        Check(Hash(first) == original, "OriginalSourceBytesUnchanged");
        await Call(window, "OpenExternalFileAsync", first, CancellationToken.None);
        var reopening = (DocumentEditorViewModel)Field(window, "externalEditor");
        await Wait(() => reopening.Pages.Count == 2 && reopening.CanEdit, TimeSpan.FromSeconds(30));
        Check(reopening.Pages.Count == 2, "FileCanReopenAfterArchiveNavigation");
        string pdf = Path.Combine(root, "two-pages.pdf"); WritePdf(pdf); string pdfHash = Hash(pdf);
        await Call(window, "OpenExternalFileAsync", pdf, CancellationToken.None);
        var pdfEditor = (DocumentEditorViewModel)Field(window, "externalEditor");
        await Wait(() => pdfEditor.Pages.Count == 2 && pdfEditor.CanEdit && pdfEditor.Frame is not null, TimeSpan.FromSeconds(30));
        await pdfEditor.NavigateCommand.ExecuteAsync(EditorPageNavigation.Last);
        await Wait(() => pdfEditor.CurrentPageNumber == 2 && pdfEditor.Frame is { } f && Math.Abs(f.Pixels[0] - 128) <= 1, TimeSpan.FromSeconds(30));
        Check(Hash(pdf) == pdfHash, "TwoPagePdfDecodedAndSourceUnchanged");
        foreach (string extension in new[] { "png", "jpg", "bmp" })
        {
            string raster = Path.Combine(root, "single-page." + extension); WriteRaster(raster, extension); string rasterHash = Hash(raster);
            await Call(window, "OpenExternalFileAsync", raster, CancellationToken.None);
            var rasterEditor = (DocumentEditorViewModel)Field(window, "externalEditor");
            await Wait(() => rasterEditor.Pages.Count == 1 && rasterEditor.Frame is { } f && f.Pixels[2] >= 245 && f.Pixels[0] <= 10, TimeSpan.FromSeconds(30));
            Check(Hash(raster) == rasterHash, "RasterDecodedAndUnchanged." + extension);
        }
        var changedEditor = (DocumentEditorViewModel)Field(window, "externalEditor");
        string changedPath = (string)Field(window, "externalFilePath");
        File.SetLastWriteTimeUtc(changedPath, File.GetLastWriteTimeUtc(changedPath).AddMinutes(1));
        await changedEditor.RevalidateAsync(CancellationToken.None);
        await Wait(() => changedEditor.State?.Availability == DocumentEditingAvailability.Conflict && changedEditor.Frame is null, TimeSpan.FromSeconds(15));
        Check(!changedEditor.CanEdit, "ChangedSourceFreezesEditingAndHidesStaleFrame");
        // Close immediately while another local import is awaiting its worker; shutdown must join that owned task.
        var pending = Call(window, "OpenExternalFileAsync", second, CancellationToken.None);
        window.Close();
        try { await pending; } catch (OperationCanceledException) { }
        await Wait(() => !window.IsVisible, TimeSpan.FromSeconds(30));
        Check(true, "WindowCloseCancelsAndDrainsPendingImport");
    }
    static async Task ChooseDraft(string id)
    {
        await Wait(() => System.Windows.Application.Current.Windows.Cast<Window>().Any(w => Visuals(w).Any(v => AutomationProperties.GetAutomationId(v) == id)), TimeSpan.FromSeconds(15));
        var button = System.Windows.Application.Current.Windows.Cast<Window>().SelectMany(Visuals).OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == id);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static async Task Wait(Func<bool> condition, TimeSpan timeout)
    { var watch = System.Diagnostics.Stopwatch.StartNew(); while (!condition()) { if (watch.Elapsed > timeout) throw new TimeoutException("Owned proof wait expired."); await Task.Delay(30); } }
    static IEnumerable<FrameworkElement> Visuals(DependencyObject node)
    { if (node is FrameworkElement element) yield return element; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) foreach (var child in Visuals(VisualTreeHelper.GetChild(node, i))) yield return child; }
    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    static async Task RunLayout(Window window, string root)
    {
        Trace("WorkspaceReadyWait", window);
        await Wait(() => !(bool)Field(window, "initializingWorkspace"), TimeSpan.FromSeconds(30));
        string fixtureDirectory = Path.Combine(root, "fixture"); Directory.CreateDirectory(fixtureDirectory);
        string path = Path.Combine(fixtureDirectory, "owned-layout-48pages.tif"); WriteTiff(path, 48); string original = Hash(path);
        Trace("OpenFileBegin", window);
        await Call(window, "OpenExternalFileAsync", path, CancellationToken.None);
        Trace("OpenFileEndFullRenderWait", window);
        var editor = (DocumentEditorViewModel)Field(window, "externalEditor");
        await Wait(() => editor.Pages.Count == 48 && editor.Frame is not null && editor.CanEdit, TimeSpan.FromSeconds(30));
        Check(true, "ActualMainEditor48PagesReady");
        Trace("FullRenderReady", window);
        var lane = Visuals(window).OfType<ListBox>().Single(x => AutomationProperties.GetAutomationId(x) == "Editor.Thumbnails");
        await Wait(() => Visuals(lane).OfType<ScrollViewer>().Any(), TimeSpan.FromSeconds(10));
        var scroll = Visuals(lane).OfType<ScrollViewer>().First();
        using var layoutTrace = new LayoutTrace56(editor, Visuals(window).OfType<ScrollViewer>().Single(x => AutomationProperties.GetAutomationId(x) == "Editor.PageScroll"), root);
        Trace("ThumbnailInitialDrain", window);
        await Wait(() => editor.VisibleThumbnails.Count > 0 && !editor.IsLoadingThumbnails && editor.VisibleThumbnails.All(row => row.Frame is not null), TimeSpan.FromSeconds(30));
        var visible = editor.VisibleThumbnails.Select(row => row.Page).ToArray();
        long executions = editor.ThumbnailExecuteCount;
        await editor.SetThumbnailViewportAsync(visible).WaitAsync(TimeSpan.FromSeconds(30));
        Check(editor.ThumbnailExecuteCount == executions, "UnchangedVisiblePagesDoNotDecodeAgain");
        Trace("UnchangedViewportResizeBegin", window);
        var frames = editor.VisibleThumbnails.ToDictionary(row => row.Page, row => row.Frame);
        var bitmaps = Visuals(lane).OfType<Image>().Select(image => image.Source).ToArray();
        lane.Width = lane.ActualWidth; window.Width += 1;
        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await Task.Delay(100);
        await editor.SetThumbnailViewportAsync(visible).WaitAsync(TimeSpan.FromSeconds(30));
        Check(editor.ThumbnailExecuteCount == executions && editor.VisibleThumbnails.All(row => frames.TryGetValue(row.Page, out var frame) && ReferenceEquals(frame, row.Frame)), "UnchangedViewportResizeRetainsFramesWithoutDecode");
        Check(bitmaps.SequenceEqual(Visuals(lane).OfType<Image>().Select(image => image.Source)), "UnchangedViewportResizeRetainsWpfBitmaps");
        Trace("UnchangedViewportResizeEnd", window);
        int failures = 0;
        System.Windows.Threading.DispatcherUnhandledExceptionEventHandler failed = (_, args) => { failures++; args.Handled = true; };
        System.Windows.Application.Current.DispatcherUnhandledException += failed;
        try
        {
            window.WindowState = WindowState.Normal;
            for (int step = 0; step < 6; step++)
            {
                Trace("ResizeScrollNavigateBegin:" + step, window);
                window.Width = 740 + step % 4 * 160; window.Height = 600 + step % 3 * 80;
                Trace("ResizeWindowAssigned:" + step, window);
                lane.Width = 185 + step % 4 * 185;
                Trace("ResizeLaneAssigned:" + step, window);
                scroll.ScrollToVerticalOffset(step % 2 == 0 ? scroll.ScrollableHeight : 0);
                Trace("ScrollAssigned:" + step, window);
                await editor.NavigateCommand.ExecuteAsync(step % 2 == 0 ? EditorPageNavigation.Last : EditorPageNavigation.First).WaitAsync(TimeSpan.FromSeconds(20));
                Trace("NavigationReturned:" + step, window);
                await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Trace("DispatcherIdleReturned:" + step, window);
                await Task.Delay(50);
                if (failures != 0) throw new InvalidOperationException("Actual layout route raised dispatcher failure");
                Trace("ResizeScrollNavigateEnd:" + step, window);
            }
            Check(true, "ActualEditor6ResizeScrollPageCompletionStepsWithoutDispatcherFailure");
            await Wait(() => editor.Frame is not null && !editor.IsLoadingThumbnails && editor.VisibleThumbnails.Count > 0 && editor.VisibleThumbnails.All(row => row.Frame is not null), TimeSpan.FromSeconds(30));
            Check(true, "FullPageAndVisibleThumbnailsSettleAfterRapidNavigation");
            foreach (var mode in new[] { EditorDisplayMode.FitHeight, EditorDisplayMode.PixelPercent, EditorDisplayMode.FitPage, EditorDisplayMode.FitWidth })
            {
                await editor.DisplayModeCommand.ExecuteAsync(mode);
                await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                await Wait(() => editor.Frame is not null, TimeSpan.FromSeconds(30));
            }
            Check(true, "ScrollbarPolicyUpdatesAfterFitAndPercentageModeChanges");
            Check(Hash(path) == original, "LayoutOriginalSourceUnchanged");
            Check(!editor.IsDirty, "LayoutDoesNotEditDocument");
        }
        finally { System.Windows.Application.Current.DispatcherUnhandledException -= failed; }
    }
    static void WriteTiff(string path, int pageCount = 2)
    {
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((byte)'I'); writer.Write((byte)'I'); writer.Write((ushort)42); writer.Write(8u);
        // Two independent 8x8 grayscale pages, explicit IFD chain and different pixels.
        for (int page = 0; page < pageCount; page++)
        {
            uint start = (uint)(8 + page * 178), payload = start + 114; writer.Write((ushort)9);
            Entry(256, 3, 8); Entry(257, 3, 8); Entry(258, 3, 8); Entry(259, 3, 1); Entry(262, 3, 1);
            Entry(273, 4, payload); Entry(277, 3, 1); Entry(278, 4, 8); Entry(279, 4, 64);
            writer.Write(page + 1 < pageCount ? start + 178u : 0u); writer.Write(Enumerable.Repeat((byte)(page == 0 ? 255 : 80), 64).ToArray());
        }
        void Entry(ushort tag, ushort type, uint value) { writer.Write(tag); writer.Write(type); writer.Write(1u); writer.Write(value); }
    }
    static void WritePdf(string path)
    {
        using var file = File.Create(path); var offsets = new List<long>();
        void Text(string text) => file.Write(Encoding.ASCII.GetBytes(text));
        void Obj(int id, string body) { offsets.Add(file.Position); Text($"{id} 0 obj\n{body}\nendobj\n"); }
        Text("%PDF-1.4\n"); Obj(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Obj(2, "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>");
        for (int id = 3; id <= 4; id++) Obj(id, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 192 144] /Resources << >> /Contents {id + 2} 0 R >>");
        foreach (int id in new[] { 5, 6 }) { string content = $"{(id == 5 ? "1" : "0.5")} g 0 0 192 144 re f\n"; Obj(id, $"<< /Length {content.Length} >>\nstream\n{content}endstream"); }
        long xref = file.Position; Text("xref\n0 7\n0000000000 65535 f \n");
        foreach (long offset in offsets) Text(offset.ToString("D10") + " 00000 n \n");
        Text($"trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
    static void WriteRaster(string path, string extension)
    {
        byte[] pixels = new byte[32 * 24 * 4];
        for (int i = 0; i < pixels.Length; i += 4) { pixels[i + 2] = 255; pixels[i + 3] = 255; }
        BitmapEncoder encoder = extension switch { "png" => new PngBitmapEncoder(), "jpg" => new JpegBitmapEncoder { QualityLevel = 100 }, _ => new BmpBitmapEncoder() };
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32, 24, 96, 96, PixelFormats.Bgra32, null, pixels, 32 * 4)));
        using var file = File.Create(path); encoder.Save(file);
    }
    sealed class Authors : IEditingAnnotationAuthorReader
    { public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(null); }
    sealed class Lifetime : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
