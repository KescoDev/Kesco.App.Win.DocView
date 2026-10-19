using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Расширение владения сеансом: общие ресурсы отрисовки отделены от независимого состояния представления этого окна.</summary>
public sealed partial class PreviewViewModel
{
    private readonly Channel<ViewResources> retired = Channel.CreateBounded<ViewResources>(new BoundedChannelOptions(8)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Task releaseTask;
    private ViewResources? resources;
    private ViewportThumbnailViewModel? thumbnails;
    /// <summary>Заимствованный контроллер области просмотра только этого представления; вызывающие используют LoadThumbnailsAsync для учёта текущего времени удержания ресурса.</summary>
    public ViewportThumbnailViewModel? Thumbnails => thumbnails;

    /// <summary>Загружает только индексы отображаемых страниц с необязательной ограниченной предварительной выборкой при точной выбранной версии и контексте.</summary>
    public async Task LoadThumbnailsAsync(IReadOnlyList<int> pages, IReadOnlyList<int>? prefetch = null, CancellationToken token = default)
    {
        var current = thumbnails; var image = selectedMetadata; var scope = folder; var lease = resources?.Lease;
        if (current is null || image is null || scope is null) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lease?.Lifetime ?? CancellationToken.None);
        // У каждой страницы собственное смещение просмотра; сохранённая ориентация добавляется подготовленным источником ровно один раз.
        var offsets = pages.Concat(prefetch ?? []).Distinct().ToDictionary(page => page, RotationForPage);
        await current.SetViewportAsync(scope, image, pages, 0, prefetch, linked.Token, pageViewRotations: offsets);
    }

    /// <summary>Читает полный каталог, получая новое собственное право удержания ресурса только при смене зафиксированного происхождения документа этого окна.</summary>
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
                    created = new(lease, new ViewportThumbnailViewModel(lease.Content)); owned = created;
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

    /// <summary>Принимает только текущее поколение метаданных; отменённые и невыбранные поколения не удерживают декодер.</summary>
    private void AdoptContent(ContentLoad loaded)
    {
        content = loaded.Catalog;
        if (loaded.Resources is { } owned) { resources = owned; SetThumbnails(owned.Thumbnails); }
        else if (thumbnails is null) SetThumbnails(new ViewportThumbnailViewModel(loaded.Catalog));
        thumbnails?.Clear();
    }
    private void SetThumbnails(ViewportThumbnailViewModel? value)
    { if (ReferenceEquals(thumbnails, value)) return; thumbnails = value; PropertyChanged?.Invoke(this, new(nameof(Thumbnails))); }

    /// <summary>Немедленно отменяет невыбранную работу и ставит освобождение в очередь без блокировки потока представления.</summary>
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
