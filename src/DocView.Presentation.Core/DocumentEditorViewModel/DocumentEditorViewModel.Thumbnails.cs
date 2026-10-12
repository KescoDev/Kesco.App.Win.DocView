using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Incremental base-only editor thumbnails, serialized on the borrowed presentation context.</summary>
public sealed partial class DocumentEditorViewModel
{
    private EditorThumbnailWork? thumbnailWork;
    private EditorThumbnailWork thumbnailSlot => thumbnailWork ??= new(this);
    private IReadOnlyList<EditingPageThumbnail> visibleThumbnails = [];
    private bool loadingThumbnails;
    private string thumbnailError = "";
    private Dictionary<Guid, (EditingPage Page, PageFrame Frame)> thumbnailPixels = [];
    /// <summary>Only realized viewport rows, in current caller order.</summary>
    public IReadOnlyList<EditingPageThumbnail> VisibleThumbnails => visibleThumbnails;
    /// <summary>Whether the single bounded consumer has unsettled demand.</summary>
    public bool IsLoadingThumbnails => loadingThumbnails;
    /// <summary>Safe request-wide failure; page errors remain on their stable rows.</summary>
    public string ThumbnailError => thumbnailError;
    internal bool IsThumbnailProjectionReady => !resolving && !projecting && projection is not null;

    /// <summary>Retains ready rows and still-needed pending pages; one sequential worker loads missing base renditions.</summary>
    /// <remarks>At most128 realized pages, no editor prefetch. Each read has a30-second deadline and owner lifetime.
    /// Authority and physical identity precede publication. Superseded callers no longer own retained work.</remarks>
    public Task SetThumbnailViewportAsync(IReadOnlyList<Guid> pages, CancellationToken token = default, bool forceRefresh = false)
    {
        ArgumentNullException.ThrowIfNull(pages); token.ThrowIfCancellationRequested();
        if (pages.Count > 128 || pages.Any(id => id == Guid.Empty) || pages.Distinct().Count() != pages.Count)
            throw new ArgumentException("Invalid editor thumbnail viewport.", nameof(pages));
        if (IsClosed || State?.Availability != DocumentEditingAvailability.Available)
        { InvalidateThumbnails(); Changed(); return Task.CompletedTask; }
        // Transient indexing/commands do not revoke physically current base pixels.
        if (resolving || projecting || projection is not { } captured) return Task.CompletedTask;
        if (pages.Any(id => !captured.Indices.ContainsKey(id))) throw new ArgumentException("Unknown editor thumbnail page.", nameof(pages));
        var retained = forceRefresh ? new Dictionary<Guid, (EditingPage Page, PageFrame Frame)>() :
            thumbnailPixels.Where(pair => pages.Contains(pair.Key) && BasePageEquals(pair.Value.Page, captured.Page(pair.Key))).ToDictionary(pair => pair.Key, pair => pair.Value);
        var previous = visibleThumbnails.ToDictionary(row => row.Page);
        var rows = pages.Select(id =>
        {
            var page = captured.Page(id)!;
            Func<bool> current = () => IsThumbnailPageCurrent(page);
            var row = previous.GetValueOrDefault(id) ?? new EditingPageThumbnail(id, captured.Indices[id] + 1, page.IsIncluded, current);
            row.Rebind(captured.Indices[id] + 1, page.IsIncluded, current);
            row.Apply(retained.TryGetValue(id, out var pixels) ? pixels.Frame : null); return row;
        }).ToArray();
        foreach (var removed in visibleThumbnails.Except(rows)) removed.Apply(null);
        thumbnailPixels = retained; visibleThumbnails = rows; thumbnailError = "";
        return thumbnailSlot.Set(rows, forceRefresh, token);
    }
    private bool IsThumbnailPageCurrent(EditingPage page)
    {
        if (IsClosed || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested) return false;
        var published = view.Subscription.Current;
        return !published.IsClosed && published.State.Availability == DocumentEditingAvailability.Available &&
            BasePageEquals(published.State.Graph.Pages.FirstOrDefault(value => value.Id == page.Id), page);
    }
    private static bool BasePageEquals(EditingPage? left, EditingPage? right) => left is not null && right is not null &&
        left.Id == right.Id && left.ArtifactId == right.ArtifactId && left.SourcePageIndex == right.SourcePageIndex &&
        left.Geometry == right.Geometry && left.Transform == right.Transform && left.Crop == right.Crop &&
        left.IsIncluded == right.IsIncluded && left.Color == right.Color;
    private void InvalidateThumbnails()
    {
        thumbnailSlot.Clear(); foreach (var row in visibleThumbnails) row.Apply(null);
        visibleThumbnails = []; thumbnailPixels.Clear(); thumbnailError = "";
    }

    /// <summary>One finite owned consumer; graph notifications cancel only a physically obsolete page.</summary>
    private sealed class EditorThumbnailWork(DocumentEditorViewModel owner) : IAsyncDisposable
    {
        private CancellationTokenSource? reading;
        private EditingPage? activePage;
        private Task pump = Task.CompletedTask;
        private TaskCompletionSource? completion;
        private CancellationToken caller;
        private bool running, closed, demand;
        private long refresh;
        private readonly HashSet<Guid> refreshPages = [];

        internal Task Set(IReadOnlyList<EditingPageThumbnail> rows, bool force, CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            if (force) { refresh++; reading?.Cancel(); refreshPages.Clear(); foreach (var row in rows) refreshPages.Add(row.Page); }
            else refreshPages.IntersectWith(rows.Select(row => row.Page));
            completion?.TrySetResult(); var request = completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            caller = token; demand = true; Cancel();
            if (!running) { running = true; owner.loadingThumbnails = true; pump = PumpAsync(); }
            owner.Changed(); return AwaitAsync(request, token);
        }
        private async Task AwaitAsync(TaskCompletionSource request, CancellationToken token)
        {
            using var registration = token.Register(() =>
            {
                if (ReferenceEquals(completion, request)) { try { reading?.Cancel(); } catch (ObjectDisposedException) { } }
                request.TrySetCanceled(token);
            });
            await request.Task;
        }
        // Existing graph projection seam calls this; annotation-only revision is not base invalidation.
        internal void Cancel()
        {
            if (activePage is { } page && (!demand || !owner.visibleThumbnails.Any(row => row.Page == page.Id) || !owner.IsThumbnailPageCurrent(page))) reading?.Cancel();
        }
        internal void Clear() { demand = false; refresh++; reading?.Cancel(); completion?.TrySetResult(); refreshPages.Clear(); }
        private async Task PumpAsync()
        {
            try
            {
                while (!closed && demand)
                {
                    if (caller.IsCancellationRequested) { completion?.TrySetCanceled(caller); break; }
                    var row = owner.visibleThumbnails.FirstOrDefault(row => row.IsIncluded && row.Frame is null && row.Error.Length == 0);
                    if (row is null) { completion?.TrySetResult(); break; }
                    var published = owner.view.Subscription.Current;
                    var page = published.State.Graph.Pages.FirstOrDefault(page => page.Id == row.Page);
                    if (published.IsClosed || published.State.Availability != DocumentEditingAvailability.Available) { owner.InvalidateThumbnails(); break; }
                    if (page is null || !page.IsIncluded) { row.Apply(null, "Страница недоступна."); continue; }
                    long epoch = refresh;
                    using var deadline = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
                    using var source = CancellationTokenSource.CreateLinkedTokenSource(owner.lifetime.Token, owner.view.DraftOwner.Lifetime, deadline.Token);
                    reading = source; activePage = page;
                    try
                    {
                        var request = new RenderEditingPage(page.Id, published.State.Graph.Revision, 240, 320,
                            new() { Mode = EditingAnnotationViewMode.Hidden }, DocumentRenderPurpose.Thumbnail) { ForceRefresh = refreshPages.Contains(page.Id) };
                        var result = await owner.view.DraftOwner.ExecuteAsync(request, source.Token);
                        if (result.State is not null && !owner.IsClosed) await owner.ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
                        if (closed || !demand || epoch != refresh || source.IsCancellationRequested || !owner.IsThumbnailPageCurrent(page)) continue;
                        var currentRow = owner.visibleThumbnails.FirstOrDefault(value => value.Page == page.Id);
                        if (currentRow is null) continue;
                        if (result.Outcome == EditingRequestOutcome.Unchanged && result.Rendered is { } rendered && rendered.Page == page.Id && rendered.Frame.Purpose == PageRenderPurpose.Thumbnail)
                        {
                            owner.thumbnailPixels[page.Id] = (page, rendered.Frame); refreshPages.Remove(page.Id); currentRow.Apply(rendered.Frame);
                        }
                        else currentRow.Apply(null, "Не удалось загрузить базовую миниатюру. Повторите загрузку.");
                    }
                    catch (OperationCanceledException) when (source.IsCancellationRequested)
                    {
                        if (deadline.IsCancellationRequested && epoch == refresh && owner.IsThumbnailPageCurrent(page))
                            owner.visibleThumbnails.FirstOrDefault(value => value.Page == page.Id)?.Apply(null, "Превышено время загрузки миниатюры.");
                    }
                    catch (Exception error)
                    {
                        if (epoch == refresh && owner.IsThumbnailPageCurrent(page))
                            owner.visibleThumbnails.FirstOrDefault(value => value.Page == page.Id)?.Apply(null, "Не удалось загрузить миниатюру.");
                        try { owner.logger.LogWarning("Editor thumbnail request failed with {ExceptionType}", error.GetType().Name); } catch { }
                    }
                    finally { if (ReferenceEquals(reading, source)) { reading = null; activePage = null; } }
                }
                completion?.TrySetResult();
            }
            finally { running = false; owner.loadingThumbnails = false; owner.Changed(); }
        }
        public async ValueTask DisposeAsync() { if (closed) return; closed = true; Clear(); await pump; }
    }
}
