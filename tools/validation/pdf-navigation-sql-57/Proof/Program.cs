using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    internal static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    internal static readonly Assembly Wpf = typeof(DocView.Presentation.Wpf.ManagementConsoleEntryPoint).Assembly;
    internal static readonly DocumentReadContext Scope = new DocumentNodeContext(1);
    internal static readonly List<object> Results = [];
    internal static readonly List<Sample> Samples = [];
    internal static string Root = "", Worker = "";
    internal static Window Window = null!;
    internal static CaptureLogs Logs = new();
    internal static CancellationToken Token;
    internal static string Stage = "Start";
    [STAThread]
    private static int Main(string[] args)
    {
        Root = Path.GetFullPath(args[0]); Directory.CreateDirectory(Root);
        Worker = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(7)); Token = deadline.Token;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 1; string? failure = null;
        app.Startup += async (_, _) =>
        {
            Window = new Window { Title = "DocView B57 owned proof", Width = 450, Height = 650 }; Window.Show();
            try
            {
                if (args.Contains("--forms"))
                { await FormsProof(args.Contains("--desktop-input")); code = 0; return; }
                await NavigationProof();
                for (int repeat = 0; repeat < 5; repeat++)
                {
                    foreach (string format in new[] { "PDF", "TIF" }) await FixtureSample(format, repeat);
                    foreach (var argument in args.Where(a => a.StartsWith("--corpus-", StringComparison.Ordinal)))
                    {
                        var pair = argument.Split('=', 2);
                        string format = pair[0] == "--corpus-pdf" ? "PDF" : "TIF";
                        await FixtureSample(format, repeat, pair[1]);
                    }
                }
                if (args.Contains("--sql")) await SqlSamples();
                code = 0;
            }
            catch (Exception error) { failure = Stage + ": " + error.GetType().Name + ": " + error.Message + "\n" + error.StackTrace; }
            finally
            {
                Window.Content = null; Window.Close();
                File.WriteAllText(Path.Combine(Root, "proof.json"), JsonSerializer.Serialize(new { Passed = code == 0, Failure = failure,
                    SourceVersion = typeof(PreviewViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    Backend = typeof(ProcessPageRenderer).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "DocViewTiffBackend")?.Value,
                    KeyboardInput = "Actual WPF routed events with calling-thread modifiers; native input reported separately; not hardware unless explicitly observed", SqlWrites = false,
                    PdfCodecCountersAvailable = typeof(DocView.Imaging.Contracts.PageFrame).GetProperty("PdfDiagnostics") is not null,
                    Samples, Checks = Results }, new JsonSerializerOptions { WriteIndented = true }));
                File.WriteAllText(Path.Combine(Root, "samples.csv"), "Route,Format,Phase,Repeat,WallMs,Decodes,PdfOpens,ReaderCalls,ActualSqlCommands,BitmapCreations,Ready,Bytes,SqlMs,PresentationWorkingSetBytes,PresentationPeakWorkingSetBytes,PdfDocumentOpenMs,PdfPageOpenMs,PdfRasterMs\n" +
                    string.Join('\n', Samples.Select(s => $"{s.Route},{s.Format},{s.Phase},{s.Repeat},{s.WallMs.ToString(System.Globalization.CultureInfo.InvariantCulture)},{s.Decodes},{s.PdfOpens},{s.ReaderCalls},{s.ActualSqlCommands},{s.BitmapCreations},{s.Ready},{s.Bytes},{s.SqlMs.ToString(System.Globalization.CultureInfo.InvariantCulture)},{s.PresentationWorkingSetBytes},{s.PresentationPeakWorkingSetBytes},{s.PdfDocumentOpenMs.ToString(System.Globalization.CultureInfo.InvariantCulture)},{s.PdfPageOpenMs.ToString(System.Globalization.CultureInfo.InvariantCulture)},{s.PdfRasterMs.ToString(System.Globalization.CultureInfo.InvariantCulture)}")));
                app.Shutdown(code);
            }
        };
        app.Run(); return code;
    }
    internal sealed record Sample(string Route, string Format, string Phase, int Repeat, double WallMs, long Decodes, long PdfOpens,
        long ReaderCalls, long ActualSqlCommands, long BitmapCreations, bool Ready, long Bytes, double SqlMs = 0,
        double PdfDocumentOpenMs = 0, double PdfPageOpenMs = 0, double PdfRasterMs = 0)
    {
        private readonly (long Working, long Peak) memory = ProcessMemory();
        public long PresentationWorkingSetBytes => memory.Working;
        public long PresentationPeakWorkingSetBytes => memory.Peak;
        private static (long, long) ProcessMemory() { using var process = Process.GetCurrentProcess(); process.Refresh(); return (process.WorkingSet64, process.PeakWorkingSet64); }
    }
    internal static async Task Until(Func<bool> ready)
    { using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Token); deadline.CancelAfter(TimeSpan.FromSeconds(35)); while (!ready()) await Task.Delay(10, deadline.Token); }
    internal static Task Layout() => Window.Dispatcher.InvokeAsync(Window.UpdateLayout, DispatcherPriority.Loaded).Task;
    internal static void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); Results.Add(new { Name = name, Passed = true }); }
    private static async Task FixtureSample(string format, int repeat, string? corpus = null)
    {
        string label = corpus is null ? format : "Corpus" + format;
        Stage = label + " " + repeat;
        string sourceRoot = Path.Combine(Root, $"fixture-{label}-{repeat}"); Directory.CreateDirectory(sourceRoot);
        string source = ArchiveImagePath.Resolve(sourceRoot, 1, format); Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        if (corpus is not null) File.Copy(corpus, source); else if (format == "PDF") Fixtures.Pdf(source); else Fixtures.Tiff(source);
        var image = new DocumentImageMetadata(1, 1, new(2026, 1, 1), 1, new(2026, 1, 1), 1, 0, default, 1, format, 96, new FileInfo(source).Length, null, "");
        await using var artifacts = new ProcessEditingArtifactProvider(Path.Combine(sourceRoot, "private"), Worker, new FixtureReader(image, sourceRoot), NullLogger<ProcessEditingArtifactProvider>.Instance);
        using var choice = artifacts.RegisterImport(source);
        var prepared = await artifacts.OpenImportAsync(choice.Selection, Token);
        image = image with { Pages = prepared.NativePages.Length };
        int[] first = Enumerable.Range(0, Math.Min(4, image.Pages)).ToArray();
        int[] away = Enumerable.Range(first.Length, Math.Min(4, image.Pages - first.Length)).ToArray();
        var reader = new FixtureReader(image, sourceRoot);
        await using var renderer = new ProcessPageRenderer(Worker, Logs.CreateLogger<ProcessPageRenderer>());
        var counted = new CountedViewer(renderer);
        var catalog = new DocumentContentCatalog(reader, reader, counted, NullLogger<DocumentContentCatalog>.Instance);
        await using (var viewport = new ViewportThumbnailViewModel(catalog))
        {
            long Decodes() => counted.Decodes;
            using var projections = new RowProjection(false);
            await viewport.PrepareImageAsync(Scope, image, Token);
            async Task Measure(string phase, int[] pages)
            {
                long before = Decodes(), opens = counted.PdfOpens, reads = reader.Reads, bitmap = projections.Creations; var pdf = counted.PdfCosts; var watch = Stopwatch.StartNew();
                await viewport.SetViewportAsync(Scope, image, pages, token: Token); projections.Bind(viewport.Visible); await Layout();
                await Window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                Samples.Add(new("Viewer", label, phase, repeat, watch.Elapsed.TotalMilliseconds, Decodes() - before, counted.PdfOpens - opens,
                    reader.Reads - reads, 0, projections.Creations - bitmap, viewport.Visible.All(r => r.Frame is not null), viewport.CachedBytes,
                    PdfDocumentOpenMs: counted.PdfCosts.DocumentMs - pdf.DocumentMs, PdfPageOpenMs: counted.PdfCosts.PageMs - pdf.PageMs, PdfRasterMs: counted.PdfCosts.RasterMs - pdf.RasterMs));
            }
            await Measure("ColdVisible", first); await Measure("Away", away);
            await Measure("WarmReturn", first); await Measure("SameGroupResize", first);
            if (image.Pages >= 84) { await Measure("BeyondBudget", Enumerable.Range(12, 72).ToArray()); await Measure("EvictedReturn", first); }
            Check(viewport.CachedBytes <= 16L * 1024 * 1024, $"ViewerBudget:{format}:{repeat}");
        }
        var draft = new CountedDraft(artifacts);
        await using var owner = await LocalDocumentEditingOwner.OpenAsync(Guid.NewGuid(), prepared,
            ct => { ct.ThrowIfCancellationRequested(); return Task.FromResult(DocumentEditingAvailability.Available); }, artifacts, draft, artifacts, new Authors(), Logs.CreateLogger<DocumentEditingSession>(), Token);
        await using var lifetime = new LocalEditorViewLifetime(owner, new Drafts());
        await using var editor = new DocumentEditorViewModel(lifetime, NullLogger<DocumentEditorViewModel>.Instance);
        await Until(() => editor.CanEdit);
        using var editorRows = new RowProjection(true);
        var ids = editor.Pages.Select(p => p.Id).ToArray();
        async Task EditorMeasure(string phase, int[] pages)
        {
            long before = draft.Decodes, opens = draft.PdfOpens, bitmap = editorRows.Creations; var pdf = draft.PdfCosts; var watch = Stopwatch.StartNew();
            await editor.SetThumbnailViewportAsync(pages.Select(p => ids[p]).ToArray(), Token); editorRows.Bind(editor.VisibleThumbnails); await Layout();
            await Window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            Samples.Add(new("Editor", label, phase, repeat, watch.Elapsed.TotalMilliseconds, draft.Decodes - before, draft.PdfOpens - opens,
                0, 0, editorRows.Creations - bitmap, editor.VisibleThumbnails.All(r => r.Frame is not null), Logs.EditorCacheBytes,
                PdfDocumentOpenMs: draft.PdfCosts.DocumentMs - pdf.DocumentMs, PdfPageOpenMs: draft.PdfCosts.PageMs - pdf.PageMs, PdfRasterMs: draft.PdfCosts.RasterMs - pdf.RasterMs));
        }
        await EditorMeasure("ColdVisible", first); await EditorMeasure("Away", away);
        await EditorMeasure("WarmReturn", first); await EditorMeasure("SameGroupResize", first);
        if (image.Pages >= 84) { await EditorMeasure("BeyondBudget", Enumerable.Range(12, 72).ToArray()); await EditorMeasure("EvictedReturn", first); }
        Console.WriteLine($"Fixture {label} repeat {repeat + 1}/5 complete");
    }
    internal sealed class CountedViewer(ProcessPageRenderer inner) : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        internal long Decodes, PdfOpens;
        internal PdfCosts57 PdfCosts;
        internal Func<CancellationToken, Task>? BeforePage;
        public async Task<PageFrame> RenderAsync(DocumentImage image, int page, int w, int h, int turns, CancellationToken ct)
        { if (BeforePage is not null) await BeforePage(ct); var frame = await inner.RenderAsync(image, page, w, h, turns, ct); Decodes++; PdfOpens += PdfOpensOf(frame); PdfCosts += CostsOf(frame); return frame; }
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int w, int h, int turns, CancellationToken ct)
        { var frame = await inner.RenderThumbnailAsync(image, page, w, h, turns, ct); Decodes++; PdfOpens += PdfOpensOf(frame); PdfCosts += CostsOf(frame); return frame; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    internal static long PdfOpensOf(PageFrame frame)
    { var pdf = frame.GetType().GetProperty("PdfDiagnostics")?.GetValue(frame); return pdf is null ? 0 : (int)pdf.GetType().GetProperty("DocumentOpens")!.GetValue(pdf)!; }
    internal record struct PdfCosts57(double DocumentMs, double PageMs, double RasterMs)
    { public static PdfCosts57 operator +(PdfCosts57 a, PdfCosts57 b) => new(a.DocumentMs + b.DocumentMs, a.PageMs + b.PageMs, a.RasterMs + b.RasterMs); }
    internal static PdfCosts57 CostsOf(PageFrame frame)
    {
        var pdf = frame.GetType().GetProperty("PdfDiagnostics")?.GetValue(frame);
        return pdf is null ? default : new((double)pdf.GetType().GetProperty("DocumentOpenMilliseconds")!.GetValue(pdf)!,
            (double)pdf.GetType().GetProperty("PageOpenMilliseconds")!.GetValue(pdf)!, (double)pdf.GetType().GetProperty("RasterMilliseconds")!.GetValue(pdf)!);
    }
    internal sealed class CountedDraft(ProcessEditingArtifactProvider inner) : IEditingArtifactRenderer, IEditingThumbnailArtifactRenderer, IEditingArtifactCacheValidator
    {
        internal long Decodes, PdfOpens;
        internal PdfCosts57 PdfCosts;
        public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view, int w, int h, CancellationToken ct)
            => inner.RenderAsync(source, page, annotations, view, w, h, ct);
        public async Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int w, int h, CancellationToken ct)
        { var frame = await inner.RenderThumbnailAsync(source, page, w, h, ct); Decodes++; PdfOpens += PdfOpensOf(frame); PdfCosts += CostsOf(frame); return frame; }
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken ct) => inner.IsCacheSourceCurrentAsync(source, ct);
    }
}
