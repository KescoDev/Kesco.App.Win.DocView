using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.PreMerge.Proof;

/// <summary>Private finite diagnosis of actual WPF pixels and production bounded PDF preparation; no SQL or transport.</summary>
internal static class Program
{
    private static readonly List<object> evidence = [];
    private static string root = "", worker = "";
    private static bool baseline;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 3) return 2;
        root = Path.GetFullPath(args[0]); worker = Path.GetFullPath(args[1]); baseline = args[2].StartsWith("baseline", StringComparison.Ordinal);
        if (Console.ReadLine() != "RUN") return 2; // The independent supervisor assigns the bounded job first.
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            int exit = 0;
            try
            {
                Directory.CreateDirectory(root);
                Step("PDF preparation"); await PdfAsync();
                if (!baseline) { Step("Vector PDF and cancellation"); await VectorAndCancelAsync(); }
                if (args[2] != "baseline-pdf")
                    foreach (bool cache in new[] { false, true })
                        foreach (bool pdf in new[] { false, true }) { Step($"WPF {pdf}/{cache}"); await UiAsync(pdf, cache); }
                Record(new { Success = true, BaselineDiagnosis = baseline, Evidence = evidence });
            }
            catch (Exception error) { exit = 1; Record(new { Success = false, FailureType = error.GetType().Name, Evidence = evidence }); }
            app.Shutdown(exit);
        };
        return app.Run();
    }
    private static void Record(object value) => File.WriteAllText(Path.Combine(root, "result.json"), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    private static void Step(string action) => File.WriteAllText(Path.Combine(root, "state.json"), JsonSerializer.Serialize(new { Version = Stopwatch.GetTimestamp(), LastAction = action, ExpectedState = action }));
    private static async Task PdfAsync()
    {
        string corpus = Environment.GetEnvironmentVariable("DOCVIEW_R08_CORPUS") ?? throw new InvalidOperationException();
        string original = Path.Combine(corpus, "mega-8.pdf");
        using (var stream = File.OpenRead(original))
            if (Convert.ToHexString(await SHA256.HashDataAsync(stream)) != "175B989B08DE6BB6B02EED95838F0ABC5FEA46FB052777F288C1E3A2C9A3A8B2") throw new InvalidDataException();
        var ports = new Ports(root, "PDF", 8, new FileInfo(original).Length); var logs = new SafeLogger();
        var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "pdf-work"), worker, ports, logs, 1251);
        bool success = false; string? failure = null; object? geometry = null;
        try
        {
            using var choice = provider.RegisterImport(original);
            await using var source = await provider.OpenImportAsync(choice.Selection, default).WaitAsync(TimeSpan.FromMinutes(2));
            if (source.NativePages.Length != 8 || source.NativePages.Any(p => p.Width != 600 || p.Height != 800)) throw new InvalidDataException();
            var native = Enumerable.Range(0, 8).Select(i => NativePage(source, i)).ToArray();
            if (native.Any(p => p.Pdf is not { QuarterTurns: 0 } facts || facts.MediaBox != new NativePdfBox(0, 0, 600, 800) || facts.EffectiveBox != new NativePdfBox(0, 0, 600, 800))) throw new InvalidDataException();
            geometry = native; success = true;
        }
        catch (Exception error) { failure = error.GetType().Name; }
        finally { await provider.DisposeAsync(); }
        int files = Directory.GetFiles(Path.Combine(root, "pdf-work"), "*", SearchOption.AllDirectories).Length;
        evidence.Add(new { Scenario = "ExactMegaPdfPreparation", Success = success, FailureType = failure, Geometry = geometry, PrivateFiles = files, WorkerDiagnostics = logs.Events });
        if (files != 0 || success == baseline) throw new InvalidOperationException();
    }
    private static NativeEditingPage NativePage(IEditingArtifactLease source, int index) =>
        (NativeEditingPage)source.GetType().GetMethod("NativePage", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(source, [index])!;
    private static async Task VectorAndCancelAsync()
    {
        string corpus = Environment.GetEnvironmentVariable("DOCVIEW_R08_CORPUS")!;
        var ports = new Ports(root, "PDF", 1000, 1);
        var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "vector-work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        try
        {
            using var choice = provider.RegisterImport(Path.Combine(corpus, "vector-1000.pdf"));
            await using var source = await provider.OpenImportAsync(choice.Selection, default).WaitAsync(TimeSpan.FromMinutes(2));
            if (source.NativePages.Length != 1000 || source.Sha256 != "811DD1344F3A58A93925718D56FA12081342D91C6D09E9A6E4F97322F0931CD5") throw new InvalidDataException();
            evidence.Add(new { Scenario = "Vector1000Pdf", Pages = source.NativePages.Length, First = NativePage(source, 0), Last = NativePage(source, 999) });
        }
        finally { await provider.DisposeAsync(); }
        var cancelled = new ProcessEditingArtifactProvider(Path.Combine(root, "cancel-work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        bool observed = false;
        try
        {
            using var choice = cancelled.RegisterImport(Path.Combine(corpus, "mega-8.pdf")); using var cancellation = new CancellationTokenSource();
            var pending = cancelled.OpenImportAsync(choice.Selection, cancellation.Token);
            try
            {
                // Wait for the worker-created partial copy, so this proves native cancellation rather than
                // merely cancelling queued admission before a process or workspace existed.
                await WaitAsync(() => PrivateFiles(Path.Combine(root, "cancel-work")) > 0 || pending.IsCompleted, 20);
                if (pending.IsCompleted) throw new InvalidOperationException("Native preparation completed before cancellation evidence.");
            }
            finally
            {
                cancellation.Cancel();
                try { await using var source = await pending; }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { observed = true; }
            }
        }
        finally { await cancelled.DisposeAsync(); }
        int vectorFiles = PrivateFiles(Path.Combine(root, "vector-work"));
        int cancelledFiles = PrivateFiles(Path.Combine(root, "cancel-work"));
        evidence.Add(new { Scenario = "NativePrepareCancellation", CancellationObserved = observed, PrivateFiles = cancelledFiles, VectorPrivateFiles = vectorFiles });
        if (!observed || vectorFiles != 0 || cancelledFiles != 0) throw new InvalidDataException();
    }
    private static int PrivateFiles(string directory) => Directory.Exists(directory) ? Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Length : 0;
    private static async Task UiAsync(bool pdf, bool cache)
    {
        string scope = Path.Combine(root, $"ui-{pdf}-{cache}"); Directory.CreateDirectory(scope);
        string archive = Path.Combine(scope, "archive"), format = pdf ? "PDF" : "TIF";
        string named = ArchiveImagePath.Resolve(archive, 501, format); Directory.CreateDirectory(Path.GetDirectoryName(named)!);
        if (pdf) FixtureCorpus.WritePdf(named); else FixtureCorpus.WriteTiff(named, 64, 96, 3);
        var ports = new Ports(archive, format, 3, new FileInfo(named).Length);
        var provider = new ProcessEditingArtifactProvider(Path.Combine(scope, "work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        var renderer = new HeldRenderer(provider);
        var access = new DocumentEditingAccessService(new(ports, NullLogger<DocumentPropertyService>.Instance), ports, NullLogger<DocumentEditingAccessService>.Instance);
        var factory = new DocumentEditingSessionFactory(access, provider, renderer, provider, ports, NullLogger<DocumentEditingSessionFactory>.Instance,
            NullLogger<DocumentEditingSession>.Instance, fullPageCacheOptions: new(Enabled: cache));
        var registry = new DocumentEditingOwnerRegistry(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var host = new DocumentEditingHostService(registry, new Discard(), NullLogger<DocumentEditingHostService>.Instance);
        var windows = new List<(Window Window, DocumentEditorViewModel Model)>(); int closing = 0, closed = 0;
        try
        {
            for (int index = 0; index < 2; index++)
            {
                var lease = await host.AcquireAsync(new(new DocumentNodeContext(1), ports.Image), default);
                var model = new DocumentEditorViewModel(lease, NullLogger<DocumentEditorViewModel>.Instance);
                var type = typeof(MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentEditorWindow", true)!;
                var window = (Window)type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single().Invoke([model, NullLoggerFactory.Instance, null, null, null, null]);
                window.Closing += (_, _) => closing++; window.Closed += (_, _) => closed++;
                windows.Add((window, model)); window.Show(); await WaitAsync(() => model.Frame is not null && !Viewport(window).IsWorking, 20);
            }
            var current = windows[0]; var modelA = current.Model; var viewport = Viewport(current.Window);
            Guid a = modelA.ActivePage!.Id, b = modelA.Pages[^1].Id;
            string pixels = Convert.ToHexString(SHA256.HashData(modelA.Frame!.Pixels));
            renderer.Hold = true; modelA.SetSelection([b], b); await Task.Delay(20); modelA.SetSelection([a], a);
            bool returned = await SettleOrDiagnoseAsync(modelA, viewport);
            evidence.Add(Snapshot("CompletedA-CancelledB-A", modelA, viewport, pdf, cache));
            if (!baseline && (!returned || pixels != Convert.ToHexString(SHA256.HashData(modelA.Frame!.Pixels)))) throw new InvalidDataException();
            for (int index = 0; index < 6; index++)
            { await modelA.NavigateCommand.ExecuteAsync(index % 2 == 0 ? EditorPageNavigation.Last : EditorPageNavigation.First); await Task.Delay(20); }
            bool rapid = await SettleOrDiagnoseAsync(modelA, viewport);
            evidence.Add(Snapshot("SixFirstLast20ms", modelA, viewport, pdf, cache));
            if (!baseline && (!rapid || modelA.ActivePage!.Id != a || pixels != Convert.ToHexString(SHA256.HashData(modelA.Frame!.Pixels)))) throw new InvalidDataException();
            if (windows[1].Model.Frame is null) throw new InvalidDataException();
            if (!baseline)
            {
                var other = windows[1]; renderer.Hold = true; renderer.DelayMilliseconds = 10000; other.Model.SetSelection([other.Model.Pages[^1].Id]);
                await WaitAsync(() => Viewport(other.Window).IsWorking, 5);
                evidence.Add(Snapshot("CloseDuringNativeDemand", other.Model, Viewport(other.Window), pdf, cache));
            }
        }
        finally
        {
            foreach (var item in windows)
                await ((Task)item.Window.GetType().GetMethod("CloseOwnedAsync")!.Invoke(item.Window, null)!).WaitAsync(TimeSpan.FromSeconds(40));
            await host.DisposeAsync(); await registry.DisposeAsync(); await provider.DisposeAsync();
        }
        int files = Directory.GetFiles(Path.Combine(scope, "work"), "*", SearchOption.AllDirectories).Length;
        evidence.Add(new { Scenario = "WpfNormalClose", Pdf = pdf, Cache = cache, Closing = closing, Closed = closed, PrivateFiles = files });
        if (closed != 2 || files != 0) throw new InvalidDataException();
    }
    private static object Snapshot(string scenario, DocumentEditorViewModel model, EditorViewportLoadCoordinator viewport, bool pdf, bool cache)
    {
        object? Field(string name) => viewport.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(viewport)?.ToString();
        return new
        {
            Scenario = scenario,
            Pdf = pdf,
            Cache = cache,
            FramePresent = model.Frame is not null,
            Active = model.ActivePage?.Id,
            FramePage = model.CurrentRenderedPage?.Page,
            FrameRevision = model.CurrentRenderedPage?.GraphRevision,
            PixelsSha256 = model.Frame is { } f ? Convert.ToHexString(SHA256.HashData(f.Pixels)) : null,
            Desired = Field("desired"),
            Processing = Field("processing"),
            Attempted = Field("attemptedPage"),
            Published = Field("publishedPage"),
            Refused = Field("refusedPage"),
            model.RenderError,
            viewport.Status,
            model.IsRendering,
            viewport.IsWorking,
            model.IsClosed
        };
    }
    private static async Task<bool> SettleOrDiagnoseAsync(DocumentEditorViewModel model, EditorViewportLoadCoordinator viewport)
    { try { await WaitAsync(() => !viewport.IsWorking && model.CurrentRenderedPage?.Page == model.ActivePage?.Id, baseline ? 2 : 20); return true; } catch (TimeoutException) { return false; } }
    private static async Task WaitAsync(Func<bool> predicate, int seconds)
    { var watch = Stopwatch.StartNew(); while (!predicate()) { if (watch.Elapsed.TotalSeconds >= seconds) throw new TimeoutException(); await Task.Delay(10); } }
    private static EditorViewportLoadCoordinator Viewport(Window window)
    { var surface = window.GetType().GetField("surface", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!; return (EditorViewportLoadCoordinator)surface.GetType().GetField("viewport", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!; }
    private sealed class HeldRenderer(ProcessEditingArtifactProvider provider) : IEditingArtifactRenderer, IEditingArtifactCacheValidator
    {
        internal bool Hold;
        internal int DelayMilliseconds = 300;
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token) => provider.IsCacheSourceCurrentAsync(source, token);
        public async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? notes, EditingAnnotationView view, int width, int height, CancellationToken token)
        { if (Hold && page.SourcePageIndex > 0) await Task.Delay(DelayMilliseconds, token); return await provider.RenderAsync(source, page, notes, view, width, height, token); }
    }
    private sealed class Discard : IEditingDraftInteraction
    { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard); }
    private sealed class SafeLogger : ILogger<ProcessEditingArtifactProvider>
    {
        internal readonly List<string> Events = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (state is IEnumerable<KeyValuePair<string, object?>> fields) Events.Add(string.Join(';', fields.Where(f => f.Key is "ExitCode" or "ExceptionType" or "Issue" or "Outcome" or "Mode" or "PeakCommittedBytes" or "PeakWorkingSetBytes" or "Observed" or "ElapsedMs").Select(f => f.Key + "=" + f.Value))); }
    }
    private sealed class Ports(string archive, string format, int pages, long bytes) : IDocumentContentReader, IArchiveLocationProvider, IDocumentPropertyStore, IEditingAnnotationAuthorReader
    {
        internal DocumentImageMetadata Image { get; } = new(501, 1, new(2026, 10, 8), 1, new(2026, 10, 8), 1, 1, new(2026, 10, 8), 1, format, pages, bytes, null, "");
        Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<DocumentContentSnapshot?>(new(1, 501, false, [Image]));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int page, CancellationToken token) => Task.FromResult<DocumentImagePage?>(new(Image, 0));
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Synthetic", archive, true)]);
        Task<DocumentPropertySnapshot?> IDocumentPropertyStore.ReadAsync(DocumentReadContext context, int documentId, CancellationToken token) => Task.FromResult<DocumentPropertySnapshot?>(new(1, 1, new(10, "Synthetic", "SYN-1", new(2026, 10, 8), false, "Synthetic"), new(2026, 10, 8), 1, 1, new(2026, 10, 8), new(2026, 10, 8), [], [], false, true, 0, DocumentPropertyFields.All));
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new NotSupportedException();
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(new(1, "synthetic-author"));
    }
}
