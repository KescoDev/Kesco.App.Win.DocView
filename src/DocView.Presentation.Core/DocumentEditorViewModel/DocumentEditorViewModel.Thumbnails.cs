using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Viewport-only draft renditions; a shared Application cache owns reuse independently of the full-page setting.</summary>
public sealed partial class DocumentEditorViewModel
{
    private readonly LatestOperation thumbnailSlot = new();
    private IReadOnlyList<EditingPageThumbnail> visibleThumbnails = [];
    private long thumbnailGeneration;
    private bool loadingThumbnails;
    private string thumbnailError = "";
    private Dictionary<Guid, (EditingPage Page, EditingPageAnnotations? Layers, PageFrame Frame, long Filter)> thumbnailPixels = [];

    /// <summary>Only realized viewport rows in caller order; the full document remains metadata-only in Pages.</summary>
    public IReadOnlyList<EditingPageThumbnail> VisibleThumbnails => visibleThumbnails;
    /// <summary>Whether this view's current bounded viewport request is still running.</summary>
    public bool IsLoadingThumbnails => loadingThumbnails;
    /// <summary>Safe viewport-wide failure; ordinary render failures are attached to their page row.</summary>
    public string ThumbnailError => thumbnailError;

    /// <summary>Loads at most 128 visible stable pages sequentially; scrolling replaces and cancels the previous generation.</summary>
    /// <remarks>The View calls and awaits this on its serialized presentation context. No prefetch, timer,
    /// native work or separate pixel cache runs here. Requests go through the same bounded shared owner queue
    /// as edits, with its authority checks and finite deadline. One 30-second viewport deadline also
    /// bounds cumulative queue/decode time; caller/view/owner cancellation is linked.
    /// graph/filter/viewport generations reject late pixels even before queued notifications reach the View.
    /// Excluded rows request no pixels. Disposal drains this slot before releasing the view's resources.</remarks>
    public Task SetThumbnailViewportAsync(IReadOnlyList<Guid> pages, CancellationToken token = default, bool forceRefresh = false)
    {
        ArgumentNullException.ThrowIfNull(pages); token.ThrowIfCancellationRequested();
        if (pages.Count > 128 || pages.Any(id => id == Guid.Empty) || pages.Distinct().Count() != pages.Count)
            throw new ArgumentException("Invalid editor thumbnail viewport.", nameof(pages));
        if (IsClosed || resolving || projecting || projection is not { } captured ||
            captured.Change.State.Availability != DocumentEditingAvailability.Available)
        { InvalidateThumbnails(); Changed(); return Task.CompletedTask; }
        if (pages.Any(id => !captured.Indices.ContainsKey(id)))
            throw new ArgumentException("Unknown editor thumbnail page.", nameof(pages));
        var retained = forceRefresh ? new Dictionary<Guid, (EditingPage Page, EditingPageAnnotations? Layers, PageFrame Frame, long Filter)>() :
            thumbnailPixels.Where(pair => pages.Contains(pair.Key) && BasePageEquals(pair.Value.Page, captured.Page(pair.Key))).ToDictionary(pair => pair.Key, pair => pair.Value);
        thumbnailGeneration++; thumbnailSlot.Cancel(); thumbnailPixels = retained;
        long generation = thumbnailGeneration, revision = captured.Change.State.Graph.Revision, filterRevision = annotationViewRevision;
        var capturedView = new EditingAnnotationView { Mode = EditingAnnotationViewMode.Hidden };
        bool Current() => IsThumbnailViewportCurrent(generation, revision, filterRevision);
        var oldRows = visibleThumbnails.ToDictionary(row => row.Page);
        var rows = pages.Select(id =>
        {
            Func<bool> current = () => IsThumbnailPageCurrent(generation, filterRevision, captured.Page(id)!, captured.Indices[id], null);
            var row = oldRows.GetValueOrDefault(id) ?? new EditingPageThumbnail(id, captured.Indices[id] + 1, captured.Page(id)!.IsIncluded, current);
            row.Rebind(captured.Indices[id] + 1, captured.Page(id)!.IsIncluded, current); return row;
        }).ToArray();
        foreach (var removed in visibleThumbnails.Except(rows)) removed.Apply(null);
        foreach (var row in rows) if (retained.TryGetValue(row.Page, out var pixels)) row.Apply(pixels.Frame); else row.Apply(null);
        visibleThumbnails = rows; Changed();
        return LoadAsync();

        async Task LoadAsync()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, view.DraftOwner.Lifetime, deadline.Token);
            await thumbnailSlot.RunAsync(async ct =>
            {
                foreach (var row in rows)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!Current()) return false;
                    if (!row.IsIncluded) continue;
                    if (row.Frame is not null) continue;
                    var result = await view.DraftOwner.ExecuteAsync(new RenderEditingPage(row.Page, revision, 240, 320,
                        capturedView, DocumentRenderPurpose.Thumbnail), ct);
                    if (result.State is not null && !IsClosed)
                        await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
                    ct.ThrowIfCancellationRequested();
                    if (!Current()) return false;
                    if (result.Outcome == EditingRequestOutcome.Unchanged && result.Rendered is { } rendered &&
                        rendered.Page == row.Page && rendered.GraphRevision == revision)
                    {
                        if (rendered.Frame.Purpose != PageRenderPurpose.Thumbnail)
                        { row.Apply(null, "Адаптер не подтвердил базовую миниатюру."); continue; }
                        thumbnailPixels[row.Page] = (captured.Page(row.Page)!, ThumbnailLayers(captured.Change.State.Graph, row.Page), rendered.Frame, filterRevision);
                        row.Apply(rendered.Frame);
                    }
                    else
                    {
                        row.Apply(null, result.Outcome switch
                        {
                            EditingRequestOutcome.TimedOut => "Превышено время загрузки миниатюры.",
                            EditingRequestOutcome.Busy => "Редактор занят. Повторите загрузку миниатюры.",
                            EditingRequestOutcome.Cancelled => "Загрузка миниатюры отменена.",
                            _ => "Не удалось отобразить миниатюру. Черновик сохранён."
                        });
                        if (result.Outcome is EditingRequestOutcome.StateChanged or EditingRequestOutcome.Unavailable or EditingRequestOutcome.Closed)
                            return false;
                    }
                }
                return true;
            }, complete =>
            {
                if (!complete && generation == thumbnailGeneration)
                { foreach (var row in rows.Where(row => row.Frame is null)) row.Apply(null, "Миниатюра устарела."); thumbnailError = "Состояние редактора изменилось. Обновите миниатюры."; }
                Changed();
            }, error =>
            {
                foreach (var row in rows) row.Apply(null, "Не удалось загрузить миниатюру.");
                thumbnailError = "Не удалось загрузить миниатюры. Черновик сохранён.";
                try { logger.LogWarning("Editor thumbnail request failed with {ExceptionType}", error.GetType().Name); } catch { }
                Changed();
            }, value => { loadingThumbnails = value; Changed(); }, linked.Token);
            if (Current() && linked.IsCancellationRequested && rows.Any(row => row.IsIncluded && row.Frame is null && row.Error.Length == 0))
            {
                string reason = deadline.IsCancellationRequested && !token.IsCancellationRequested
                    ? "Превышено время загрузки миниатюр." : "Загрузка миниатюр отменена.";
                foreach (var row in rows.Where(row => row.IsIncluded && row.Frame is null && row.Error.Length == 0)) row.Apply(null, reason);
                thumbnailError = reason; Changed();
            }
        }
    }

    /// <summary>Checks both window-local generation and the owner's current publication, not just delayed projected metadata.</summary>
    private bool IsThumbnailViewportCurrent(long generation, long revision, long filterRevision)
    {
        if (generation != thumbnailGeneration || filterRevision != annotationViewRevision || IsClosed ||
            lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
            State is not { Availability: DocumentEditingAvailability.Available } state || state.Graph.Revision != revision) return false;
        var published = view.Subscription.Current;
        return !published.IsClosed && published.State.Availability == DocumentEditingAvailability.Available && published.State.Graph.Revision == revision;
    }

    private static EditingPageAnnotations? ThumbnailLayers(DocumentEditingSnapshot graph, Guid page) => graph.Annotations?.GetValueOrDefault(page);

    private bool IsThumbnailPageCurrent(long generation, long filter, EditingPage page, int index, EditingPageAnnotations? layers)
    {
        if (IsClosed ||
            lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested) return false;
        var current = view.Subscription.Current;
        return !current.IsClosed && current.State.Availability == DocumentEditingAvailability.Available &&
            index >= 0 && index < current.State.Graph.Pages.Length && BasePageEquals(current.State.Graph.Pages[index], page);
    }
    private static bool BasePageEquals(EditingPage? left, EditingPage? right) => left is not null && right is not null &&
        left.Id == right.Id && left.ArtifactId == right.ArtifactId && left.SourcePageIndex == right.SourcePageIndex &&
        left.Geometry == right.Geometry && left.Transform == right.Transform && left.Crop == right.Crop &&
        left.IsIncluded == right.IsIncluded && left.Color == right.Color;

    /// <summary>Retires the viewport immediately; cached pixels remain bounded by their independent Application owner.</summary>
    private void InvalidateThumbnails()
    {
        thumbnailGeneration++; thumbnailSlot.Cancel();
        foreach (var row in visibleThumbnails) row.Apply(null);
        visibleThumbnails = []; thumbnailError = "";
        thumbnailPixels.Clear();
    }
}
