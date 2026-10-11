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
    { Frame = frame; Error = error; PropertyChanged?.Invoke(this, new(nameof(Frame))); PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(AccessibleDescription))); }
}

/// <summary>Window-owned serialized viewport work: visible pages first, bounded optional prefetch and managed-pixel cache.</summary>
/// <remarks>The View calls/awaits SetViewportAsync on its presentation context. LatestOperation serializes the
/// async consumer and cancels obsolete generations; at most 128 visible and two prefetch pages are requested.
/// It does not queue every document page or create a polling timer. Every hit rechecks the exact authorized
/// revision/rotation. Only immutable base pixels are cached; visible requests compose fresh DB layers afterward.
/// Prefetch skips overlays. Close cancels and drains the owned slot before releasing cached/display references.</remarks>
public sealed class ViewportThumbnailViewModel(DocumentContentCatalog content) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation loading = new();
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
        long version = ++generation; loading.Cancel(); foreach (var row in visible) row.Apply(null);
        visible = pages.Select(x => new PageThumbnail(x)).ToArray(); error = ""; Changed();
        var rows = visible.ToArray(); var ahead = (prefetch ?? []).Except(pages).Distinct().ToArray();
        return loading.RunAsync(async ct =>
        {
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested(); var frame = await Load(context, image, row.PageIndex, viewQuarterTurns, ct);
                if (!closed && version == generation && !ct.IsCancellationRequested) row.Apply(frame);
            }
            foreach (int page in ahead) { ct.ThrowIfCancellationRequested(); await Load(context, image, page, viewQuarterTurns, ct, visiblePage: false); }
            return true;
        }, _ => Changed(), failure =>
        {
            cache.Clear(); foreach (var row in visible) row.Apply(null);
            error = failure is DocumentContentException or PreviewException ? failure.Message : "Не удалось загрузить миниатюры. Обновите документ.";
            Changed();
        }, value => { busy = value; Changed(); }, token);
    }

    private async Task<PageFrame> Load(DocumentReadContext context, DocumentImageMetadata image, int page, int rotation,
        CancellationToken caller, bool visiblePage = true)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller, limit.Token);
        var token = linked.Token;
        var current = await content.RevalidatePageAsync(context, image, page, token);
        token.ThrowIfCancellationRequested(); var key = new DocumentRenditionKey(context, image, page, 240, 320, (rotation + current.StoredQuarterTurns) % 4);
        if (!cache.TryGet(key, out var frame))
        {
            frame = await content.RenderSourceAsync(context, image, page, 240, 320, rotation, token, DocumentRenderPurpose.Thumbnail);
            var confirmed = await content.RevalidatePageAsync(context, image, page, token);
            token.ThrowIfCancellationRequested();
            if (confirmed.StoredQuarterTurns != current.StoredQuarterTurns) throw new DocumentContentException("Поворот страницы изменился. Обновите миниатюры.");
            cache.Put(key, frame);
        }
        // The cache holds only file pixels: signatures/artwork can change without a new image revision.
        return visiblePage ? await content.ComposePageAsync(context, image, page, rotation, current.StoredQuarterTurns, frame!, token) : frame!;
    }
    /// <summary>Preempts pending decode/prefetch while retaining already authorized visible/cache frames.</summary>
    public void CancelPending() { generation++; loading.Cancel(); }
    /// <summary>Clears old authority's display/cache immediately, before any new selection can complete.</summary>
    public void Clear() { generation++; loading.Cancel(); foreach (var row in visible) row.Apply(null); visible = []; cache.Clear(); error = ""; Changed(); }
    /// <summary>Cancels and observes every owned operation before releasing cached pixels.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; Clear(); await loading.DisposeAsync(); }
    private void Changed() { PropertyChanged?.Invoke(this, new(nameof(Visible))); PropertyChanged?.Invoke(this, new(nameof(IsBusy))); PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(CachedBytes))); }
}
