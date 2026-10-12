using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>One visible page's thumbnail state; created only when the viewport requests it.</summary>
public sealed class PageThumbnail : INotifyPropertyChanged
{
    /// <summary>Zero-based document page; never an image/document identity.</summary>
    public int PageIndex { get; }
    /// <summary>One-based page label for a virtualized View.</summary>
    public int PageNumber => PageIndex + 1;
    /// <summary>Borrowed immutable cache frame, or null while pending/offscreen/unavailable.</summary>
    public PageFrame? Frame { get; private set; }
    /// <summary>Safe page-level error; no filenames or provider exception text.</summary>
    public string Error { get; private set; } = "";
    /// <summary>Accessible state for the realized thumbnail; loading is distinct from a decoded page or failure.</summary>
    public string AccessibleDescription => Frame is not null ? $"Миниатюра страницы {PageNumber} загружена" :
        Error.Length > 0 ? Error : $"Миниатюра страницы {PageNumber} загружается";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    internal PageThumbnail(int pageIndex) { PageIndex = pageIndex; }
    internal void Apply(PageFrame? frame, string error = "")
    { if (ReferenceEquals(Frame, frame) && Error == error) return; Frame = frame; Error = error; PropertyChanged?.Invoke(this, new(nameof(Frame))); PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(AccessibleDescription))); }
}

/// <summary>Window-owned serialized viewport work: visible pages first, bounded optional prefetch and managed-pixel cache.</summary>
/// <remarks>The View calls/awaits SetViewportAsync on its presentation context. LatestOperation serializes the
/// async consumer and cancels obsolete generations; at most 128 visible and two prefetch pages are requested.
/// It does not queue every document page or create a polling timer. Every hit rechecks the exact authorized
/// revision/rotation when new pixels are requested. Only immutable base-only thumbnail pixels are cached/displayed.
/// Retained ready rows do no IO on geometry changes; content/revocation notifications Clear them.
/// One owned pump loads sequentially and only cancels an in-flight page removed from visible/prefetch demand.</remarks>
public sealed class ViewportThumbnailViewModel(DocumentContentCatalog content) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? currentRead;
    private int currentPage = -1;
    private Task pump = Task.CompletedTask;
    private Demand? demand;
    private TaskCompletionSource? completion;
    private readonly HashSet<int> prefetched = [];
    private sealed record Demand(DocumentReadContext Context, DocumentImageMetadata Image, int Rotation, int[] Ahead, CancellationToken Token);
    private readonly DocumentRenditionCache cache = new();
    private IReadOnlyList<PageThumbnail> visible = [];
    private long generation;
    private bool closed, busy;
    private string error = "";
    /// <summary>Current viewport only, in caller order; offscreen frames lose their display references.</summary>
    public IReadOnlyList<PageThumbnail> Visible => visible;
    /// <summary>Current bounded request generation is still loading.</summary>
    public bool IsBusy => busy;
    /// <summary>Safe authority/revision error for the current generation.</summary>
    public string Error => error;
    /// <summary>Byte-accounted cache size for performance validation.</summary>
    public long CachedBytes => cache.Bytes;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Loads requested visible pages sequentially and optional prefetch afterwards; a new viewport cancels obsolete work.</summary>
    public Task SetViewportAsync(DocumentReadContext context, DocumentImageMetadata image, IReadOnlyList<int> pages,
        int viewQuarterTurns = 0, IReadOnlyList<int>? prefetch = null, CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(closed, this);
        if (pages.Count > 128 || pages.Any(x => x < 0 || image.Pages > 0 && x >= image.Pages) || pages.Distinct().Count() != pages.Count
            || viewQuarterTurns is < 0 or > 3 || prefetch?.Count > 2 || prefetch?.Any(x => x < 0 || image.Pages > 0 && x >= image.Pages) == true)
            throw new ArgumentException("Invalid thumbnail viewport.");
        token.ThrowIfCancellationRequested();
        bool sameSource = demand is { } old && old.Context == context && old.Image == image && old.Rotation == viewQuarterTurns;
        if (!sameSource) { generation++; currentRead?.Cancel(); foreach (var row in visible) row.Apply(null); cache.Clear(); prefetched.Clear(); }
        var retained = sameSource ? visible.ToDictionary(row => row.PageIndex) : [];
        var next = pages.Select(index => retained.GetValueOrDefault(index) ?? new PageThumbnail(index)).ToArray();
        foreach (var row in visible.Except(next)) row.Apply(null);
        var ahead = (prefetch ?? []).Except(pages).Distinct().ToArray();
        demand = new(context, image, viewQuarterTurns, ahead, token);
        if (currentPage >= 0 && !pages.Contains(currentPage) && !ahead.Contains(currentPage)) currentRead?.Cancel();
        completion?.TrySetResult(); completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested = completion; visible = next; error = "";
        foreach (var row in next.Where(row => row.Frame is null)) row.Apply(null);
        Changed();
        if (!busy) { busy = true; pump = PumpAsync(); }
        return AwaitDemandAsync(requested, token);
    }

    private async Task AwaitDemandAsync(TaskCompletionSource requested, CancellationToken token)
    {
        using var registration = token.Register(() =>
        {
            // Superseded callers no longer own a retained in-flight page.
            if (ReferenceEquals(completion, requested)) { try { currentRead?.Cancel(); } catch (ObjectDisposedException) { } }
            requested.TrySetCanceled(token);
        });
        await requested.Task;
    }
    private async Task PumpAsync()
    {
        try
        {
            while (!closed && demand is { } captured)
            {
                if (captured.Token.IsCancellationRequested) { completion?.TrySetCanceled(captured.Token); break; }
                var row = visible.FirstOrDefault(row => row.Frame is null && row.Error.Length == 0);
                int page = row?.PageIndex ?? captured.Ahead.FirstOrDefault(index => !prefetched.Contains(index), -1);
                if (page < 0) { completion?.TrySetResult(); break; }
                long sourceGeneration = generation;
                using var reading = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                currentRead = reading; currentPage = page;
                try
                {
                    var frame = await Load(captured.Context, captured.Image, page, captured.Rotation, reading.Token);
                    if (!closed && sourceGeneration == generation && !reading.IsCancellationRequested)
                    {
                        prefetched.Add(page);
                        visible.FirstOrDefault(value => value.PageIndex == page)?.Apply(frame);
                    }
                }
                catch (OperationCanceledException) when (reading.IsCancellationRequested) { }
                catch (Exception failure)
                {
                    if (sourceGeneration == generation)
                    {
                        // Authority/integrity failures revoke this demand, including retained old frames.
                        cache.Clear(); foreach (var value in visible) value.Apply(null);
                        error = failure is DocumentContentException or PreviewException ? failure.Message : "Не удалось загрузить миниатюры. Обновите документ.";
                        completion?.TrySetResult(); break;
                    }
                }
                finally { if (ReferenceEquals(currentRead, reading)) { currentRead = null; currentPage = -1; } }
            }
        }
        finally { busy = false; Changed(); }
    }

    private async Task<PageFrame> Load(DocumentReadContext context, DocumentImageMetadata image, int page, int rotation,
        CancellationToken caller, bool visiblePage = true)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller, limit.Token);
        var token = linked.Token;
        var current = await content.RevalidatePageAsync(context, image, page, token);
        token.ThrowIfCancellationRequested(); var key = new DocumentRenditionKey(context, image, page, 240, 320, (rotation + current.StoredQuarterTurns) % 4, DocumentRenderPurpose.Thumbnail);
        if (!cache.TryGet(key, out var frame))
        {
            frame = await content.RenderSourceAsync(context, image, page, 240, 320, rotation, token, DocumentRenderPurpose.Thumbnail);
            var confirmed = await content.RevalidatePageAsync(context, image, page, token);
            token.ThrowIfCancellationRequested();
            if (confirmed.StoredQuarterTurns != current.StoredQuarterTurns) throw new DocumentContentException("Поворот страницы изменился. Обновите миниатюры.");
            cache.Put(key, frame);
        }
        // The cache holds only file pixels: signatures/artwork can change without a new image revision.
        return frame!;
    }
    /// <summary>Preempts pending decode/prefetch while retaining already authorized visible/cache frames.</summary>
    public void CancelPending() { generation++; currentRead?.Cancel(); demand = null; completion?.TrySetResult(); }
    /// <summary>Clears old authority's display/cache immediately, before any new selection can complete.</summary>
    public void Clear() { CancelPending(); foreach (var row in visible) row.Apply(null); visible = []; cache.Clear(); prefetched.Clear(); error = ""; Changed(); }
    /// <summary>Cancels and observes every owned operation before releasing cached pixels.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; Clear(); await lifetime.CancelAsync(); try { await pump; } finally { lifetime.Dispose(); } }
    private void Changed() { PropertyChanged?.Invoke(this, new(nameof(Visible))); PropertyChanged?.Invoke(this, new(nameof(IsBusy))); PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(CachedBytes))); }
}
