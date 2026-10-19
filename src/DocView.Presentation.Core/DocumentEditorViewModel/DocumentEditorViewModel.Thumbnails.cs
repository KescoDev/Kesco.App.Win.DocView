using DocView.Application;
using System.Collections.Immutable;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Постепенно загружаемые базовые миниатюры редактора, выполняемые последовательно в заимствованном контексте представления.</summary>
public sealed partial class DocumentEditorViewModel
{
    private EditorThumbnailWork? thumbnailWork;
    private EditorThumbnailWork thumbnailSlot => thumbnailWork ??= new(this);
    private IReadOnlyList<EditingPageThumbnail> visibleThumbnails = [];
    private bool loadingThumbnails;
    private string thumbnailError = "";
    private Dictionary<Guid, (EditingPage Page, PageFrame Frame)> thumbnailPixels = [];
    private sealed record ThumbnailRefusal(EditingThumbnailFailure Policy, long At);
    private readonly Dictionary<Guid, (EditingPage Page, ThumbnailRefusal Failure)> thumbnailFailures = [];
    private readonly Dictionary<Guid, ThumbnailRefusal> thumbnailArtifactFailures = [];
    private TimeProvider thumbnailClock = TimeProvider.System;
    /// <summary>Страницы-кандидаты, отклонённые сохранёнными правилами допуска после ошибки, а не вызовами собственного механизма.</summary>
    public long ThumbnailRetrySuppressedCount { get; private set; }
    /// <summary>Фактические допуски ExecuteAsync миниатюр, отдельные от запросов основной страницы.</summary>
    public long ThumbnailExecuteCount { get; private set; }
    /// <summary>Только созданные строки области просмотра в текущем порядке вызывающего кода.</summary>
    public IReadOnlyList<EditingPageThumbnail> VisibleThumbnails => visibleThumbnails;
    /// <summary>Указывает наличие незавершённых запросов у единственного ограниченного потребителя.</summary>
    public bool IsLoadingThumbnails => loadingThumbnails;
    /// <summary>Безопасная ошибка всего запроса; ошибки страниц остаются в их постоянных строках.</summary>
    public string ThumbnailError => thumbnailError;
    internal bool IsThumbnailProjectionReady => !resolving && !projecting && projection is not null;

    /// <summary>Сохраняет готовые строки и ещё нужные ожидающие страницы; один последовательный исполнитель загружает недостающие базовые представления.</summary>
    /// <remarks>At most128 realized pages, no editor prefetch. Each read has a30-second deadline and owner lifetime.
    /// Authority and physical identity precede publication. Superseded callers no longer own retained work.</remarks>
    public Task SetThumbnailViewportAsync(IReadOnlyList<Guid> pages, CancellationToken token = default, bool forceRefresh = false)
        => SetThumbnailViewportCore(pages, token, forceRefresh, newExternalDemand: true);

    // Projection/notification reconciliation updates rows but cannot manufacture a new retry pass.
    internal Task ReconcileThumbnailViewportAsync(IReadOnlyList<Guid> pages, CancellationToken token, bool forceRefresh, bool newExternalDemand)
        => SetThumbnailViewportCore(pages, token, forceRefresh, newExternalDemand);

    private Task SetThumbnailViewportCore(IReadOnlyList<Guid> pages, CancellationToken token, bool forceRefresh, bool newExternalDemand)
    {
        ArgumentNullException.ThrowIfNull(pages); token.ThrowIfCancellationRequested();
        if (pages.Count > 128 || pages.Any(id => id == Guid.Empty) || pages.Distinct().Count() != pages.Count)
            throw new ArgumentException("Invalid editor thumbnail viewport.", nameof(pages));
        if (IsClosed || State?.Availability != DocumentEditingAvailability.Available)
        { InvalidateThumbnails(); Changed(); return Task.CompletedTask; }
        // Временная индексация и команды не отменяют физически актуальные базовые пиксели.
        if (resolving || projecting || projection is not { } captured) return Task.CompletedTask;
        if (pages.Any(id => !captured.Indices.ContainsKey(id))) throw new ArgumentException("Unknown editor thumbnail page.", nameof(pages));
        if (forceRefresh)
            foreach (var id in pages) { thumbnailFailures.Remove(id); thumbnailArtifactFailures.Remove(captured.Page(id)!.ArtifactId); }
        var retained = forceRefresh ? new Dictionary<Guid, (EditingPage Page, PageFrame Frame)>() :
            thumbnailPixels.Where(pair => pages.Contains(pair.Key) && BasePageEquals(pair.Value.Page, captured.Page(pair.Key))).ToDictionary(pair => pair.Key, pair => pair.Value);
        var previous = visibleThumbnails.ToDictionary(row => row.Page);
        var rows = pages.Select(id =>
        {
            var page = captured.Page(id)!;
            Func<bool> current = () => IsThumbnailPageCurrent(page);
            var row = previous.GetValueOrDefault(id) ?? new EditingPageThumbnail(id, captured.Indices[id] + 1, page.IsIncluded, current);
            row.Rebind(captured.Indices[id] + 1, page.IsIncluded, current);
            var failure = ThumbnailFailureFor(page);
            if (failure is not null && !CanRetryThumbnail(failure)) ThumbnailRetrySuppressedCount++;
            row.Apply(failure is null && retained.TryGetValue(id, out var pixels) ? pixels.Frame : null,
                failure is null ? "" : "Не удалось загрузить базовую миниатюру. Обновите явно или смените источник."); return row;
        }).ToArray();
        foreach (var removed in visibleThumbnails.Except(rows)) removed.Apply(null);
        thumbnailPixels = retained; visibleThumbnails = rows;
        thumbnailError = rows.Any(row => thumbnailArtifactFailures.ContainsKey(captured.Page(row.Page)!.ArtifactId)) ? "Источник миниатюр не прошёл проверку." : "";
        try { logger.LogDebug(new EventId(2157, "EditorThumbnailAdmission"),
            "Editor thumbnail viewport {VisiblePages}, refresh {ExplicitRefresh}, suppressed {SuppressedCount}, executions {ExecuteCount}",
            string.Join(',', pages), forceRefresh, ThumbnailRetrySuppressedCount, ThumbnailExecuteCount); } catch { }
        return thumbnailSlot.Set(rows, forceRefresh, token, newExternalDemand);
    }
    private ThumbnailRefusal? ThumbnailFailureFor(EditingPage page)
    {
        if (thumbnailArtifactFailures.TryGetValue(page.ArtifactId, out var artifact)) return artifact;
        if (!thumbnailFailures.TryGetValue(page.Id, out var failure)) return null;
        if (BasePageEquals(failure.Page, page)) return failure.Failure;
        thumbnailFailures.Remove(page.Id); return null;
    }
    private bool CanRetryThumbnail(ThumbnailRefusal failure) => !failure.Policy.Terminal &&
        thumbnailClock.GetElapsedTime(failure.At) >= TimeSpan.FromSeconds(10);
    private bool CanLoadThumbnail(Guid id)
    {
        var page = view.Subscription.Current.State.Graph.Pages.FirstOrDefault(page => page.Id == id);
        return page is not null && (ThumbnailFailureFor(page) is not { } failure || CanRetryThumbnail(failure));
    }
    private void RecordThumbnailFailure(EditingPage page, EditingThumbnailFailure policy)
    {
        var failure = new ThumbnailRefusal(policy, thumbnailClock.GetTimestamp());
        if (policy.ArtifactWide)
        {
            thumbnailArtifactFailures[page.ArtifactId] = failure;
            foreach (var id in thumbnailPixels.Where(pair => pair.Value.Page.ArtifactId == page.ArtifactId).Select(pair => pair.Key).ToArray()) thumbnailPixels.Remove(id);
            foreach (var row in visibleThumbnails)
                if (view.Subscription.Current.State.Graph.Pages.FirstOrDefault(value => value.Id == row.Page)?.ArtifactId == page.ArtifactId)
                    row.Apply(null, "Источник миниатюр не прошёл проверку. Обновите явно или смените источник.");
            thumbnailError = "Источник миниатюр не прошёл проверку.";
        }
        else
        {
            thumbnailFailures[page.Id] = (page, failure); thumbnailPixels.Remove(page.Id);
            visibleThumbnails.FirstOrDefault(row => row.Page == page.Id)?.Apply(null, "Не удалось загрузить базовую миниатюру. Обновите явно или смените источник.");
        }
        // Ресурсы источника не удерживаются. При достижении конечных пределов вытесняются старейшие отсоединённые идентификаторы.
        while (thumbnailFailures.Count > 256) thumbnailFailures.Remove(thumbnailFailures.First().Key);
        while (thumbnailArtifactFailures.Count > 128) thumbnailArtifactFailures.Remove(thumbnailArtifactFailures.First().Key);
        try { logger.LogWarning(new EventId(2158, "EditorThumbnailFailureAdmission"),
            "Editor thumbnail page {PageId}, artifact {ArtifactId}, source page {SourcePage}, classification {FailureCode}, terminal {Terminal}, artifact wide {ArtifactWide}, executions {ExecuteCount}",
            page.Id, page.ArtifactId, page.SourcePageIndex, policy.Code, policy.Terminal, policy.ArtifactWide, ThumbnailExecuteCount); } catch { }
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
        visibleThumbnails = []; thumbnailPixels.Clear(); thumbnailFailures.Clear(); thumbnailArtifactFailures.Clear(); thumbnailError = "";
    }

    /// <summary>Один конечный потребитель с владельцем; уведомления графа отменяют только физически устаревшую страницу.</summary>
    private sealed class EditorThumbnailWork(DocumentEditorViewModel owner) : IAsyncDisposable
    {
        private CancellationTokenSource? reading;
        private EditingPage? activePage;
        private Task pump = Task.CompletedTask;
        private TaskCompletionSource? completion;
        private CancellationToken caller;
        private bool running, closed, demand;
        private long refresh;
        private long rotationsRefreshed;
        private readonly HashSet<Guid> refreshPages = [];
        // One physical identity per visible page, at most128 entries; retained reads also count for newer overlapping demand.
        private readonly Dictionary<Guid, EditingPage> attempted = [];

        internal Task Set(IReadOnlyList<EditingPageThumbnail> rows, bool force, CancellationToken token, bool newExternalDemand)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            if (force || newExternalDemand)
            {
                attempted.Clear();
                if (!force && reading is { IsCancellationRequested: false } && activePage is { } retained &&
                    rows.Any(row => row.Page == retained.Id) && owner.IsThumbnailPageCurrent(retained))
                    attempted[retained.Id] = retained;
            }
            foreach (var id in attempted.Keys.Where(id => !rows.Any(row => row.Page == id) ||
                !BasePageEquals(attempted[id], owner.view.Subscription.Current.State.Graph.Pages.FirstOrDefault(page => page.Id == id))).ToArray()) attempted.Remove(id);
            // Допустимость проверяется при принятии потребности: истечение паузы при чтении соседней страницы не открывает этот проход заново.
            foreach (var row in rows)
            {
                var page = owner.view.Subscription.Current.State.Graph.Pages.FirstOrDefault(page => page.Id == row.Page);
                if (page is not null && owner.ThumbnailFailureFor(page) is { } refusal && !owner.CanRetryThumbnail(refusal))
                    attempted[page.Id] = page;
            }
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
        internal void Clear() { demand = false; refresh++; reading?.Cancel(); completion?.TrySetResult(); refreshPages.Clear(); attempted.Clear(); }
        private bool CanAttempt(Guid id)
        {
            var page = owner.view.Subscription.Current.State.Graph.Pages.FirstOrDefault(page => page.Id == id);
            return page is not null && (!attempted.TryGetValue(id, out var previous) || !BasePageEquals(previous, page));
        }
        private async Task PumpAsync()
        {
            using var panelRoute = DatabaseActivity.RoutePanel(owner, "Thumbnails");
            long started = System.Diagnostics.Stopwatch.GetTimestamp(); long before = owner.ThumbnailExecuteCount;
            try
            {
                while (!closed && demand)
                {
                    if (caller.IsCancellationRequested) { completion?.TrySetCanceled(caller); break; }
                    var row = owner.visibleThumbnails.FirstOrDefault(row => row.IsIncluded && row.Frame is null && CanAttempt(row.Page) && owner.CanLoadThumbnail(row.Page));
                    if (row is null) { completion?.TrySetResult(); break; }
                    var published = owner.view.Subscription.Current;
                    var page = published.State.Graph.Pages.FirstOrDefault(page => page.Id == row.Page);
                    if (published.IsClosed || published.State.Availability != DocumentEditingAvailability.Available) { owner.InvalidateThumbnails(); break; }
                    if (page is null || !page.IsIncluded) { row.Apply(null, "Страница недоступна."); continue; }
                    long epoch = refresh;
                    using var deadline = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
                    using var source = CancellationTokenSource.CreateLinkedTokenSource(owner.lifetime.Token, owner.view.DraftOwner.Lifetime, deadline.Token);
                    reading = source; activePage = page; attempted[page.Id] = page;
                    try
                    {
                        var missing = owner.visibleThumbnails.Where(value => value.IsIncluded && value.Frame is null && owner.CanLoadThumbnail(value.Page)).Select(value => value.Page).ToImmutableArray();
                        var prepared = await owner.view.DraftOwner.ExecuteAsync(new PrepareEditingThumbnails(missing, published.State.Graph.Revision,
                            epoch != rotationsRefreshed), source.Token);
                        if (prepared.Outcome != EditingRequestOutcome.Unchanged)
                        {
                            if (prepared.Outcome is EditingRequestOutcome.StateChanged or EditingRequestOutcome.Busy) continue;
                            if (prepared.Outcome is EditingRequestOutcome.Cancelled or EditingRequestOutcome.Closed) break;
                            foreach (var id in missing)
                            {
                                var failed = published.State.Graph.Pages.First(value => value.Id == id);
                                attempted[id] = failed; owner.RecordThumbnailFailure(failed, new("TransientFailure", false, false));
                            }
                            continue;
                        }
                        if (closed || !demand || epoch != refresh || source.IsCancellationRequested || !owner.IsThumbnailPageCurrent(page)) continue;
                        rotationsRefreshed = epoch;
                        var request = new RenderEditingPage(page.Id, published.State.Graph.Revision, ThumbnailProfile.Width, ThumbnailProfile.Height,
                            new() { Mode = EditingAnnotationViewMode.Hidden }, DocumentRenderPurpose.Thumbnail) { ForceRefresh = refreshPages.Contains(page.Id) };
                        owner.ThumbnailExecuteCount++;
                        var result = await owner.view.DraftOwner.ExecuteAsync(request, source.Token);
                        if (result.State is not null && !owner.IsClosed) await owner.ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
                        if (closed || !demand || epoch != refresh || source.IsCancellationRequested || !owner.IsThumbnailPageCurrent(page)) continue;
                        var currentRow = owner.visibleThumbnails.FirstOrDefault(value => value.Page == page.Id);
                        if (currentRow is null) continue;
                        if (result.Outcome == EditingRequestOutcome.Unchanged && result.Rendered is { } rendered && rendered.Page == page.Id && rendered.Frame.Purpose == PageRenderPurpose.Thumbnail)
                        {
                            owner.thumbnailPixels[page.Id] = (page, rendered.Frame); refreshPages.Remove(page.Id); currentRow.Apply(rendered.Frame);
                            owner.thumbnailFailures.Remove(page.Id);
                        }
                        else if (result.Outcome is EditingRequestOutcome.Cancelled or EditingRequestOutcome.Closed) break;
                        else { refreshPages.Remove(page.Id); owner.RecordThumbnailFailure(page, result.ThumbnailFailure ?? new("TransientFailure", false, false)); }
                    }
                    catch (OperationCanceledException) when (source.IsCancellationRequested)
                    {
                        if (deadline.IsCancellationRequested && epoch == refresh && owner.IsThumbnailPageCurrent(page))
                            owner.RecordThumbnailFailure(page, new("TimedOut", false, false));
                    }
                    catch (Exception error)
                    {
                        if (epoch == refresh && owner.IsThumbnailPageCurrent(page))
                            owner.RecordThumbnailFailure(page, EditingThumbnailFailure.Classify(error));
                        try { owner.logger.LogWarning("Editor thumbnail request failed with {ExceptionType}", error.GetType().Name); } catch { }
                    }
                    finally { if (ReferenceEquals(reading, source)) { reading = null; activePage = null; } }
                }
                completion?.TrySetResult();
            }
            finally
            {
                running = false; owner.loadingThumbnails = false;
                try { owner.logger.LogDebug(new EventId(2159, "EditorThumbnailDrain"),
                    "Editor thumbnail pump settled in {ElapsedMs} ms, admitted {ExecuteDelta}, suppressed {SuppressedCount}, visible {VisibleCount}, closed {Closed}",
                    System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, owner.ThumbnailExecuteCount - before,
                    owner.ThumbnailRetrySuppressedCount, owner.visibleThumbnails.Count, closed); } catch { }
                owner.Changed();
            }
        }
        public async ValueTask DisposeAsync() { if (closed) return; closed = true; Clear(); await pump; }
    }
}
