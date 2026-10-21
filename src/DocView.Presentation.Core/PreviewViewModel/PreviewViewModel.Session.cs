using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Session ownership extension: shared renderer resources are separate from this window's independent presentation state.</summary>
public sealed partial class PreviewViewModel
{
    private readonly Channel<ViewResources> retired = Channel.CreateBounded<ViewResources>(new BoundedChannelOptions(8)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Task releaseTask;
    private ViewResources? resources;
    private ViewportThumbnailViewModel? thumbnails;
    /// <summary>Borrowed viewport controller for this View only; callers use LoadThumbnailsAsync to include the current lease lifetime.</summary>
    public ViewportThumbnailViewModel? Thumbnails => thumbnails;

    /// <summary>Loads just realized page indices, with optional bounded prefetch, under the exact selected revision/context.</summary>
    public async Task LoadThumbnailsAsync(IReadOnlyList<int> pages, IReadOnlyList<int>? prefetch = null, CancellationToken token = default)
    {
        var current = thumbnails; var image = selectedMetadata; var scope = folder; var lease = resources?.Lease;
        if (current is null || image is null || scope is null) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lease?.Lifetime ?? CancellationToken.None);
        // Each page has its own view offset; stored orientation is added by the prepared source exactly once.
        var offsets = pages.Concat(prefetch ?? []).Distinct().ToDictionary(page => page, RotationForPage);
        await current.SetViewportAsync(scope, image, pages, 0, prefetch, linked.Token, pageViewRotations: offsets);
    }

    /// <summary>Reads a complete catalog, acquiring a new owned lease only when this window changes its captured document origin.</summary>
    private async Task<ContentLoad> ReadContentAsync(DocumentReadContext scope, int document, CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Content");
        ViewResources? created = null;
        try
        {
            DocumentContentCatalog catalog;
            if (sessions is not null)
            {
                var key = new DocumentSessionKey(scope, document);
                if (resources is { } previous && (previous.Lease.Key != key || previous.Lease.Lifetime.IsCancellationRequested))
                {
                    resources = null; content = null; SetThumbnails(null); await previous.DisposeAsync();
                }
                var owned = resources;
                if (owned is null)
                {
                    var lease = await sessions.AcquireAsync(key, token);
                    created = new(lease, new ViewportThumbnailViewModel(lease.Content, ownerLifetime: lease.Lifetime)); owned = created;
                }
                catalog = owned.Lease.Content;
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, owned.Lease.Lifetime);
                var snapshot = await catalog.ReadAsync(scope, document, linked.Token);
                linked.Token.ThrowIfCancellationRequested(); return new(snapshot, catalog, owned, created is not null);
            }
            catalog = content ?? throw new InvalidOperationException("Content catalog is unavailable.");
            return new(await catalog.ReadAsync(scope, document, token), catalog, null, false);
        }
        catch { if (created is not null) await created.DisposeAsync(); throw; }
    }

    /// <summary>Adopts only the current metadata generation; canceled/unselected generations keep no decoder lease.</summary>
    private void AdoptContent(ContentLoad loaded)
    {
        content = loaded.Catalog;
        if (loaded.Resources is { } owned) { resources = owned; SetThumbnails(owned.Thumbnails); }
        else if (thumbnails is null) SetThumbnails(new ViewportThumbnailViewModel(loaded.Catalog));
        thumbnails?.Clear();
    }
    private void SetThumbnails(ViewportThumbnailViewModel? value)
    { if (ReferenceEquals(thumbnails, value)) return; thumbnails = value; PropertyChanged?.Invoke(this, new(nameof(Thumbnails))); }

    /// <summary>Cancels unselected work immediately and queues teardown without blocking the presentation thread.</summary>
    /// <remarks>One consumer and eight queued resources. If capacity is full, retain the single canceled current
    /// resource for the next awaited bind/disposal; never drop ownership, create a task per clear or grow a list.</remarks>
    private void RetireCurrent()
    {
        thumbnails?.Clear();
        if (resources is not { } owned) return;
        owned.Lease.CancelRequests(); content = null; SetThumbnails(null);
        if (retired.Writer.TryWrite(owned)) resources = null;
    }
    private async Task ReleaseRetiredAsync()
    {
        var failures = new List<Exception>(); int count = 0;
        await foreach (var owned in retired.Reader.ReadAllAsync().ConfigureAwait(false))
            try { await owned.DisposeAsync().ConfigureAwait(false); } catch (Exception error) { count++; if (failures.Count < 16) failures.Add(error); }
        if (count > 0) throw new AggregateException($"Document view resource cleanup failed {count} times (first sixteen retained).", failures);
    }
    private async Task CloseSessionsAsync()
    {
        var remaining = resources; var fixedThumbnails = remaining is null ? thumbnails : null; resources = null; SetThumbnails(null);
        retired.Writer.TryComplete();
        try { if (remaining is not null) await remaining.DisposeAsync(); if (fixedThumbnails is not null) await fixedThumbnails.DisposeAsync(); }
        finally { await releaseTask; }
    }
    private sealed record ContentLoad(DocumentContentSnapshot? Snapshot, DocumentContentCatalog Catalog,
        ViewResources? Resources, bool NewlyAcquired);
    private sealed class ViewResources(DocumentViewLease lease, ViewportThumbnailViewModel thumbnails) : IAsyncDisposable
    {
        internal DocumentViewLease Lease { get; } = lease;
        internal ViewportThumbnailViewModel Thumbnails { get; } = thumbnails;
        public async ValueTask DisposeAsync() { try { await Thumbnails.DisposeAsync(); } finally { await Lease.DisposeAsync(); } }
    }
}
