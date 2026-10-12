using System.Collections.Immutable;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>One event-driven consumer for current-page metadata/frame and realized editor thumbnails.</summary>
/// <remarks>The View owns this coordinator, publishes resize/scroll demands on the editor's serialized
/// presentation context, and awaits disposal before releasing the borrowed editor. Capacity-one wakeups
/// coalesce input; one active operation is observed/cancelled/drained. No timer, IO/native API, global cache
/// or unbounded producer task lives here. Shared Application queues retain authority/native/deadline ownership.</remarks>
public sealed class EditorViewportLoadCoordinator : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentEditorViewModel editor;
    private readonly ILogger logger;
    private readonly Channel<bool> wakeups = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest, AllowSynchronousContinuations = false });
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private CancellationTokenSource? active;
    private Phase phase;
    private Demand? desired, processing;
    private PageKey? publishedPage, refusedPage;
    private ThumbnailKey? attemptedThumbnails;
    private Task thumbnailTask = Task.CompletedTask;
    private long thumbnailDemand;
    private long externalThumbnailIntent, admittedExternalThumbnailIntent;
    private bool thumbnailPending;
    private EditorDetailViewport? detail;
    private DetailKey? attemptedDetail;
    private ImmutableArray<Guid> visible = [];
    private int width, height;
    private long refresh;
    private bool stopping;
    private Task? disposal;

    /// <summary>Attaches state events without starting native work until an actual viewport is supplied.</summary>
    public EditorViewportLoadCoordinator(DocumentEditorViewModel editor, ILogger<EditorViewportLoadCoordinator> logger)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        editor.PropertyChanged += EditorChanged;
        consumer = ConsumeAsync();
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>One owned inspection/render/thumbnail operation is active; queued coalesced demand is not parallel work.</summary>
    public bool IsWorking => active is not null || thumbnailPending;
    /// <summary>Safe failure text, cleared by a changed demand or explicit refresh; no automatic retry loop.</summary>
    public string Status { get; private set; } = "";

    /// <summary>Publishes bounded render dimensions and at most 128 realized stable page IDs; performs no decode on the input event.</summary>
    /// <remarks>The View already translates viewport/DPI/zoom to requested pixel caps. Empty rows suppress
    /// thumbnails but still allow the active frame. Invisible/excluded pages never trigger eager metadata loads.</remarks>
    public void SetViewport(int maxWidth, int maxHeight, IReadOnlyList<Guid> realizedPages, Guid? resizeOperation = null,
        EditorDetailViewport? detailViewport = null)
    {
        ArgumentNullException.ThrowIfNull(realizedPages);
        if (maxWidth is < 1 or > PageProtocol.MaxDimension || maxHeight is < 1 or > PageProtocol.MaxDimension ||
            (long)maxWidth * maxHeight > PageProtocol.MaxPixels || realizedPages.Count > 128 ||
            realizedPages.Any(id => id == Guid.Empty) || realizedPages.Distinct().Count() != realizedPages.Count)
            throw new ArgumentException("Invalid editor viewport.");
        if (detailViewport is { } detailRequest && (detailRequest.Width is < 1 or > PageProtocol.MaxDimension ||
            detailRequest.Height is < 1 or > PageProtocol.MaxDimension || (long)detailRequest.Width * detailRequest.Height > PageProtocol.MaxPixels ||
            !detailRequest.Source.IsFinite || detailRequest.Source.Width <= 0 || detailRequest.Source.Height <= 0 ||
            !detailRequest.Placement.IsFinite || detailRequest.Placement.Width <= 0 || detailRequest.Placement.Height <= 0))
            throw new ArgumentException("Invalid editor detail viewport.");
        if (stopping) return;
        if (width != maxWidth || height != maxHeight || !visible.SequenceEqual(realizedPages) || detail != detailViewport)
            externalThumbnailIntent++;
        width = maxWidth; height = maxHeight; visible = realizedPages.ToImmutableArray(); detail = detailViewport;
        editor.SetDetailViewport(detailViewport); Reconcile(resizeOperation);
    }
    /// <summary>Retries current demand explicitly, without turning a render error notification into an automatic reload.</summary>
    public void Refresh()
    { if (stopping) return; refresh++; externalThumbnailIntent++; Reconcile(); }

    private void EditorChanged(object? sender, PropertyChangedEventArgs args) => Reconcile();
    /// <summary>Coalesces identity changes, cancels stale/user-preempted work and resumes only unsettled demand after busy ends.</summary>
    private void Reconcile(Guid? resizeOperation = null)
    {
        if (stopping) return;
        var next = Capture();
        if (next is not null) next = next with { ResizeOperation = resizeOperation };
        bool changed = !Same(desired, next);
        if (changed)
        {
            if (desired?.Detail != next?.Detail) attemptedDetail = null;
            // A refusal settles only this uninterrupted intent. Returning to a page creates new demand.
            if (desired?.Page != next?.Page) refusedPage = null;
            desired = next; Status = ""; Changed();
        }
        if (active is not null && (next is null || editor.IsCommandRunning || processing?.Page != next.Page ||
            phase == Phase.Detail && processing?.Detail != next.Detail)) active.Cancel();
        if (next is not null && Ready && (HasPublishedFrame(next.Page) || refusedPage == next.Page) && !Same(attemptedThumbnails, next.Thumbnails))
            QueueThumbnails(next.Thumbnails);
        // Excluded active rows have no full-page demand, but their metadata and the remaining base thumbnails still update.
        if (next is null && Ready && editor.State is { Availability: DocView.Application.DocumentEditingAvailability.Available } state &&
            visible.All(id => state.Graph.Pages.Any(page => page.Id == id)))
        {
            var thumbnails = new ThumbnailKey(state.Graph.Revision, 0, visible, refresh, externalThumbnailIntent);
            if (!Same(attemptedThumbnails, thumbnails)) QueueThumbnails(thumbnails);
        }
        if (next is not null && (changed || active is null && Ready && NeedsWork(next))) wakeups.Writer.TryWrite(true);
    }
    private bool Ready => editor.CanEdit;
    /// <summary>Immediate publication gate precedes asynchronous indexing; unloaded/stale scopes wait for a later state event.</summary>
    private Demand? Capture()
    {
        if (width == 0 || editor.ActivePage is not { IsIncluded: true } page || editor.State is not { } state ||
            !editor.IsCurrentPageIntent(page.Id, state.Graph.Revision)) return null;
        var pageKey = new PageKey(page.Id, state.Graph.Revision, editor.AnnotationViewRevision, width, height, refresh);
        var thumbnails = new ThumbnailKey(state.Graph.Revision, 0, visible, refresh, externalThumbnailIntent);
        return new(pageKey, thumbnails, Detail: detail is null ? null : new(pageKey, detail));
    }
    private bool NeedsPage(PageKey target) => refusedPage != target && !HasPublishedFrame(target);
    /// <summary>A past publication is reusable only while its actual current, authorized frame still exists.</summary>
    private bool HasPublishedFrame(PageKey target) => publishedPage == target &&
        editor.CurrentRenderedPage is { } frame && frame.Page == target.Page && frame.GraphRevision == target.Revision;
    private bool NeedsDetail(Demand target) => target.Detail is not null && attemptedDetail != target.Detail;
    private bool NeedsWork(Demand target) => NeedsPage(target.Page) || NeedsDetail(target);

    /// <summary>Separate bounded base demand; main-page cancellation cannot cancel retained thumbnail pages.</summary>
    private void QueueThumbnails(ThumbnailKey target)
    {
        if (!editor.IsThumbnailProjectionReady) return; // A transient index must not settle demand before its real publication.
        bool force = attemptedThumbnails is { } previous && previous.Refresh != target.Refresh;
        bool external = admittedExternalThumbnailIntent != target.ExternalIntent;
        admittedExternalThumbnailIntent = target.ExternalIntent;
        attemptedThumbnails = target; long generation = ++thumbnailDemand; thumbnailPending = true;
        Task previousTask = thumbnailTask;
        var request = editor.ReconcileThumbnailViewportAsync(target.Pages, lifetime.Token, force, external);
        thumbnailTask = ObserveAsync();
        async Task ObserveAsync()
        {
            try { await previousTask; await request; }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception error)
            {
                Status = "Не удалось обновить миниатюры. Повторите загрузку.";
                try { logger.LogWarning("Editor thumbnails failed with {ExceptionType}", error.GetType().Name); } catch { }
            }
            finally { if (generation == thumbnailDemand) thumbnailPending = false; Changed(); }
        }
    }

    /// <summary>Owns every returned task; metadata first, active frame before thumbnails, no retry unless demand changed.</summary>
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (bool _ in wakeups.Reader.ReadAllAsync(lifetime.Token))
            {
                if (!Ready || desired is not { } target || !NeedsWork(target)) continue;
                using var correlation = target.ResizeOperation is { } parent ? logger.BeginScope(new Dictionary<string, object> { ["ParentId"] = parent, ["Action"] = "ResizeEditorCommit" }) : null;
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                active = cancellation; processing = target; Changed();
                try
                {
                    if (NeedsPage(target.Page))
                    {
                        phase = Phase.Metadata;
                        if (!await editor.LoadActiveAnnotationsAsync(cancellation.Token))
                        {
                            cancellation.Token.ThrowIfCancellationRequested();
                            refusedPage = target.Page;
                            Status = "Не удалось загрузить заметки страницы. Повторите загрузку."; continue;
                        }
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (desired?.Page != target.Page || !Ready) continue;
                        phase = Phase.Page;
                        await editor.LoadActivePageAsync(target.Page.Width, target.Page.Height, cancellation.Token);
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (desired?.Page != target.Page || !Ready) continue;
                        if (editor.CurrentRenderedPage is { } frame && frame.Page == target.Page.Page && frame.GraphRevision == target.Page.Revision)
                            publishedPage = target.Page;
                        else if (editor.RenderError.Length > 0)
                            refusedPage = target.Page; // A real codec/authority refusal waits for new intent or Refresh.
                        else continue; // Preempted publication is unsettled; never remember it as a refusal.
                    }
                    if (desired is not { } latest || latest.Page != target.Page || !Ready) continue;
                    if (NeedsDetail(latest) && latest.Detail is { } region)
                    {
                        processing = latest; phase = Phase.Detail;
                        await editor.LoadDetailAsync(region.Viewport, cancellation.Token);
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (desired?.Detail != region || !Ready) continue;
                        attemptedDetail = region;
                    }
                    if (desired is not { } settled || settled.Page != target.Page || !Ready) continue;
                    latest = settled;
                    if (!Same(attemptedThumbnails, latest.Thumbnails)) QueueThumbnails(latest.Thumbnails);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                catch (Exception error)
                {
                    // Record the failed demand to prevent PropertyChanged/error callbacks from causing retry spin.
                    if (!cancellation.IsCancellationRequested && desired?.Page == target.Page) refusedPage = target.Page;
                    Status = "Не удалось обновить область редактора. Повторите загрузку.";
                    try { logger.LogWarning("Editor viewport {Phase} failed with {ExceptionType}", phase, error.GetType().Name); } catch { }
                }
                finally
                {
                    active = null; processing = null; phase = Phase.None; Changed(); Reconcile();
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private static bool Same(Demand? left, Demand? right) => ReferenceEquals(left, right) ||
        left is not null && right is not null && left.Page == right.Page && left.Detail == right.Detail && Same(left.Thumbnails, right.Thumbnails);
    private static bool Same(ThumbnailKey? left, ThumbnailKey? right) => ReferenceEquals(left, right) ||
        left is not null && right is not null && left.Revision == right.Revision && left.FilterRevision == right.FilterRevision &&
        left.Refresh == right.Refresh && left.ExternalIntent == right.ExternalIntent && left.Pages.AsSpan().SequenceEqual(right.Pages.AsSpan());
    private void Changed() => PropertyChanged?.Invoke(this, new(null));

    /// <summary>Detaches producers, cancels active native demand and awaits the one consumer before editor teardown.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; editor.PropertyChanged -= EditorChanged;
        wakeups.Writer.TryComplete(); lifetime.Cancel(); active?.Cancel();
        await consumer; await thumbnailTask; desired = null; visible = []; lifetime.Dispose(); Changed();
    }

    private enum Phase { None, Metadata, Page, Detail }
    /// <summary>Metadata identity for the active rendition; current display pixels can be reused when only the thumbnail viewport scrolls.</summary>
    private sealed record PageKey(Guid Page, long Revision, long FilterRevision, int Width, int Height, long Refresh);
    /// <summary>Bounded viewport identity; sequence equality is at most 128 IDs, independent of total page count.</summary>
    private sealed record ThumbnailKey(long Revision, long FilterRevision, ImmutableArray<Guid> Pages, long Refresh, long ExternalIntent);
    private sealed record DetailKey(PageKey Page, EditorDetailViewport Viewport);
    private sealed record Demand(PageKey Page, ThumbnailKey Thumbnails, Guid? ResizeOperation = null, DetailKey? Detail = null);
}
