using System.Data;
using System.Diagnostics;
using System.Text.Json;
using System.IO;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

/// <summary>Short read-only actual SQL/viewmodel/native-worker measurements; no fabricated archive authority or writes.</summary>
internal static class SqlThumbnailProof56
{
    internal static async Task Run(string root, ILoggerFactory logs)
    {
        var configuration = LegacyDatabaseConnections.Resolve()[LegacyDatabaseRole.Documents];
        var database = new Counted(configuration.CreateExecutor(logs.CreateLogger<SqlDatabaseExecutor>(), readOnlyMetadataProbe: true));
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        var priorCursor = System.Windows.Input.Mouse.OverrideCursor;
        var cursorType = System.Reflection.Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.DatabaseWaitCursor", true)!;
        using var cursor = (IDisposable)Activator.CreateInstance(cursorType, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
            null, [dispatcher], null)!;
        bool rotationCursorObserved = false;
        using var activity = DatabaseActivity.ObserveChanges(async change =>
        {
            if (change.Entering && database.RotationBatchActive)
                await dispatcher.InvokeAsync(() => rotationCursorObserved |= System.Windows.Input.Mouse.OverrideCursor == System.Windows.Input.Cursors.Wait,
                    System.Windows.Threading.DispatcherPriority.Background);
        });
        var reader = new SqlDocumentContentReader(database, Environment.MachineName);
        var scope = new DocumentNodeContext(119);
        using var safety = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        var samples = new List<object>();
        Func<long> decoded = () => 0;
        async Task Measure(string route, string phase, int repeat, Func<Task> action, Func<bool> ready)
        {
            var before = database.Snapshot(); long decodeBefore = decoded(); var watch = Stopwatch.StartNew(); string? failure = null; bool cancelled = false;
            try { await action(); } catch (OperationCanceledException) { cancelled = true; } catch (Exception error) { failure = error.GetType().Name; }
            samples.Add(new { Route = route, Phase = phase, Repeat = repeat, Ms = watch.Elapsed.TotalMilliseconds, Ready = ready(), Cancelled = cancelled, Failure = failure,
                ThumbnailDecodeCalls = decoded() - decodeBefore, Sql = database.Snapshot().ToDictionary(x => x.Key, x => x.Value - before.GetValueOrDefault(x.Key)) });
        }
        for (int repeat = 0; repeat < 5; repeat++)
        {
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"), logs.CreateLogger<ProcessPageRenderer>());
            var countedRenderer = new CountedViewer(renderer); decoded = () => countedRenderer.Decodes;
            var catalog = new DocumentContentCatalog(reader, reader, countedRenderer, logs.CreateLogger<DocumentContentCatalog>());
            await using var viewer = new PreviewViewModel(catalog);
            await Measure("Viewer", "ImageLoad", repeat, () => viewer.SelectContextAsync(scope,
                new DocumentDetails(119, "fixture", "fixture", "", null, "", 0, null, default, default), safety.Token), () => viewer.SelectedImage is not null && viewer.Frame is not null);
            if (viewer.SelectedImage is not { Pages: >= 12 } image) { samples.Add(new { Route = "Viewer", Blocked = "NoAccessible12PageSource", Repeat = repeat }); continue; }
            int[] first = [0, 1, 2, 3, 4, 5], next = [4, 5, 6, 7, 8, 9];
            bool Ready() => viewer.Thumbnails?.Visible.Count > 0 && viewer.Thumbnails.Visible.All(x => x.Frame is not null);
            await Measure("Viewer", "Cold", repeat, () => viewer.LoadThumbnailsAsync(first, token: safety.Token), Ready);
            await Measure("Viewer", "ScrollOverlap", repeat, () => viewer.LoadThumbnailsAsync(next, token: safety.Token), Ready);
            await Measure("Viewer", "WarmReturn", repeat, () => viewer.LoadThumbnailsAsync(first, token: safety.Token), Ready);
            var frames = viewer.Thumbnails!.Visible.Select(x => x.Frame).ToArray();
            await Measure("Viewer", "SamePagesResize", repeat, () => viewer.LoadThumbnailsAsync(first, token: safety.Token),
                () => Ready() && frames.Zip(viewer.Thumbnails.Visible).All(x => ReferenceEquals(x.First, x.Second.Frame)));

            if (image.Bytes > 128 * 1024 * 1024) { samples.Add(new { Route = "Editor", Blocked = "MeasurementCopyBudget128MiB", Repeat = repeat }); continue; }
            await using var artifacts = new ProcessEditingArtifactProvider(Path.Combine(root, "editing-" + repeat),
                Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"), reader, logs.CreateLogger<ProcessEditingArtifactProvider>());
            var access = new DocumentEditingAccessService(new DocumentPropertyService(new SqlDocumentPropertyStore(database), logs.CreateLogger<DocumentPropertyService>()), reader, logs.CreateLogger<DocumentEditingAccessService>());
            var authors = new UnusedAuthors();
            var draftRenderer = new CountedDraft(artifacts); decoded = () => draftRenderer.Decodes;
            var factory = new DocumentEditingSessionFactory(access, artifacts, draftRenderer, artifacts, authors,
                logs.CreateLogger<DocumentEditingSessionFactory>(), logs.CreateLogger<DocumentEditingSession>());
            await using var registry = new DocumentEditingOwnerRegistry(factory, logs.CreateLogger<DocumentEditingOwnerRegistry>());
            await using var host = new DocumentEditingHostService(registry, new ReadOnlyDrafts(), logs.CreateLogger<DocumentEditingHostService>());
            DocumentEditorViewModel? editor = null;
            try
            {
                await Measure("Editor", "ImageLoad", repeat, async () =>
                {
                    var lease = await host.AcquireAsync(new(scope, image), safety.Token);
                    editor = new(lease, logs.CreateLogger<DocumentEditorViewModel>());
                    await Until(() => editor.CanEdit, safety.Token);
                }, () => editor?.CanEdit == true);
                if (editor is null || !editor.CanEdit) continue;
                var ids = editor.Pages.Select(x => x.Id).ToArray();
                bool EditorReady() => editor.VisibleThumbnails.Count > 0 && editor.VisibleThumbnails.All(x => x.Frame is not null);
                await Measure("Editor", "Cold", repeat, () => editor.SetThumbnailViewportAsync(ids.Take(6).ToArray(), safety.Token), EditorReady);
                await Measure("Editor", "ScrollOverlap", repeat, () => editor.SetThumbnailViewportAsync(ids.Skip(4).Take(6).ToArray(), safety.Token), EditorReady);
                await Measure("Editor", "WarmReturn", repeat, () => editor.SetThumbnailViewportAsync(ids.Take(6).ToArray(), safety.Token), EditorReady);
                var cached = editor.VisibleThumbnails.Select(x => x.Frame).ToArray();
                await Measure("Editor", "SamePagesResize", repeat, () => editor.SetThumbnailViewportAsync(ids.Take(6).ToArray(), safety.Token),
                    () => EditorReady() && cached.Zip(editor.VisibleThumbnails).All(x => ReferenceEquals(x.First, x.Second.Frame)));
            }
            finally { if (editor is not null) await editor.DisposeAsync(); }
        }
        bool viewerSurfacePassed = await ViewerSurfaceProof56.Run(reader, logs, safety.Token);
        if (DatabaseActivity.ActiveCount != 0) throw new InvalidOperationException("SQL activity did not drain.");
        await dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        bool cursorRestored = System.Windows.Input.Mouse.OverrideCursor == priorCursor;
        if (!rotationCursorObserved || !cursorRestored) throw new InvalidOperationException("Actual rotation batch wait cursor did not enter/restore.");
        File.WriteAllText(Path.Combine(root, "thumbnail-sql56.json"), JsonSerializer.Serialize(new { ReadOnly = true, ActualSql = true, ActualWorker = true,
            ActualViewerAndEditorViewModels = true, MainWindowDbCompositionAcceptance = false, ActualViewerSurfacePassed = viewerSurfacePassed,
            RotationBatchWaitCursorObserved = rotationCursorObserved, WaitCursorRestored = cursorRestored, DatabaseDrained = true, Samples = samples }, new JsonSerializerOptions { WriteIndented = true }));
    }
    private static async Task Until(Func<bool> ready, CancellationToken token)
    { var watch = Stopwatch.StartNew(); while (!ready()) { if (watch.Elapsed > TimeSpan.FromSeconds(15)) throw new TimeoutException("Editor projection did not settle."); await Task.Delay(20, token); } }
    private sealed class UnusedAuthors : IEditingAnnotationAuthorReader
    { public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => throw new NotSupportedException("Thumbnail measurements do not read annotation authors."); }
    private sealed class ReadOnlyDrafts : IEditingDraftInteraction
    { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Cancel); }
    private sealed class CountedViewer(ProcessPageRenderer inner) : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        internal long Decodes;
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token) => inner.RenderAsync(image, page, width, height, turns, token);
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token)
        { Decodes++; return inner.RenderThumbnailAsync(image, page, width, height, turns, token); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask; // Borrowed real renderer is disposed by the enclosing sample.
    }
    private sealed class CountedDraft(ProcessEditingArtifactProvider inner) : IEditingArtifactRenderer, IEditingThumbnailArtifactRenderer, IEditingArtifactCacheValidator
    {
        internal long Decodes;
        public Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view, int width, int height, CancellationToken token)
            => inner.RenderAsync(source, page, annotations, view, width, height, token);
        public Task<PageFrame> RenderThumbnailAsync(IEditingArtifactLease source, EditingPage page, int width, int height, CancellationToken token)
        { Decodes++; return inner.RenderThumbnailAsync(source, page, width, height, token); }
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token) => inner.IsCacheSourceCurrentAsync(source, token);
    }
    private sealed class Counted(INonTransactionalDatabaseExecutor inner) : INonTransactionalDatabaseExecutor
    {
        private readonly Dictionary<string, int> counts = [];
        private int rotationBatchActive;
        internal bool RotationBatchActive => Volatile.Read(ref rotationBatchActive) > 0;
        internal Dictionary<string, int> Snapshot() { lock (counts) return new(counts); }
        public async Task<IReadOnlyList<T>> QueryAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            lock (counts) counts[operation] = counts.GetValueOrDefault(operation) + 1;
            bool rotation = operation == "Content.ThumbnailRotations";
            if (rotation) Interlocked.Increment(ref rotationBatchActive);
            try { return await inner.QueryAsync<T>(operation, sql, parameters, token, type).ConfigureAwait(false); }
            finally { if (rotation) Interlocked.Decrement(ref rotationBatchActive); }
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
            => throw new NotSupportedException("Read-only thumbnail measurements prohibit writes.");
    }
}
