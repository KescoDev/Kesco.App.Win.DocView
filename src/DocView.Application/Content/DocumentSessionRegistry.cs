using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Ключ общего сеанса содержимого включает зафиксированный источник; одного идентификатора документа недостаточно для объединения разных полномочий.</summary>
public sealed record DocumentSessionKey(DocumentReadContext Context, int DocumentId);

/// <summary>Заимствует службы содержимого одного сеанса для окна; вызывающая сторона владеет заимствованием и освобождает его асинхронно.</summary>
/// <remarks>Viewport state belongs to each presentation controller, not this shared lease. Lifetime cancels on owner release
/// or registry shutdown. Services/renderer must never be disposed directly by a single window.</remarks>
public sealed class DocumentViewLease : IAsyncDisposable
{
    private readonly DocumentSessionRegistry registry;
    private readonly CancellationTokenSource lifetime;
    private readonly CancellationToken lifetimeToken;
    private int released;
    /// <summary>Зафиксированные разрешённый источник и идентификатор документа, независимые от WPF.</summary>
    public DocumentSessionKey Key { get; }
    /// <summary>Заимствованный каталог точных изображений, общий для потребителей сеанса.</summary>
    public DocumentContentCatalog Content { get; }
    /// <summary>Отмена, передаваемая представлением запросам своего сеанса.</summary>
    public CancellationToken Lifetime => lifetimeToken;
    /// <summary>Немедленно останавливает текущие запросы представления; освобождение остаётся отдельной управляемой асинхронной операцией.</summary>
    /// <remarks>Presentation calls on unselection before enqueueing lease teardown. A canceled lease cannot be reused.</remarks>
    public void CancelRequests() { if (Volatile.Read(ref released) == 0) try { lifetime.Cancel(); } catch (ObjectDisposedException) {/* Параллельное освобождение завершено. */} }
    internal DocumentViewLease(DocumentSessionRegistry registry, DocumentSessionKey key, DocumentContentCatalog content, CancellationToken token)
    { this.registry = registry; Key = key; Content = content; lifetime = CancellationTokenSource.CreateLinkedTokenSource(token); lifetimeToken = lifetime.Token; }
    /// <summary>Отменяет работу представления и освобождает одного потребителя; последний потребитель дожидается завершения отрисовки сеанса.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref released, 1) != 0) return;
        try { await lifetime.CancelAsync().ConfigureAwait(false); }
        finally { try { await registry.ReleaseAsync(this).ConfigureAwait(false); } finally { lifetime.Dispose(); } }
    }
}

/// <summary>Владеет ограниченными ресурсами документов нескольких окон и общим лимитом активных декодеров.</summary>
/// <remarks>Composition owns the registry. Acquire creates one session per exact origin/document and one consumer lease
/// per window. Last release disposes the renderer, never another window's viewport. Maximum eight live sessions,
/// sixteen leases per session and two active decodes by default. Factory must allocate a lazy owned adapter;
/// it must not synchronously open files or start a blocking native UI/runtime on the caller thread.
/// Registry operations are asynchronous on any context, no Dispatcher/timer and no fire-and-forget tasks.
/// Shutdown cancels all leases and drains every renderer; callers first close their presentation controllers.</remarks>
public sealed class DocumentSessionRegistry : IAsyncDisposable
{
    private readonly IDocumentContentReader reader;
    private readonly IArchiveLocationProvider locations;
    private readonly Func<IImagePageRenderer> factory;
    private readonly ILogger<DocumentContentCatalog> logger;
    private readonly DocumentFullPageCache fullPages;
    private readonly IDocumentPageOverlayComposer? overlays;
    private readonly IManagementDiagnostics? management;
    // Serializes registration and retiring-session publication; native cleanup never holds this gate.
    private readonly SemaphoreSlim gate = new(1, 1);
    // Protects the maximum number of simultaneously allocating native decoder frames across all sessions.
    private readonly SemaphoreSlim decoders;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<DocumentSessionKey, Session> sessions = [];
    private readonly int maximumSessions, maximumLeases;
    private bool closed;
    // Ensures concurrent shutdown callers await the same complete cleanup, not just the closed flag.
    private readonly object shutdownSync = new();
    private Task? shutdown;
    /// <summary>Создаёт реестр с явными ограничениями ресурсов и заимствованными адаптерами метаданных и размещения.</summary>
    public DocumentSessionRegistry(IDocumentContentReader reader, IArchiveLocationProvider locations, Func<IImagePageRenderer> factory,
        ILogger<DocumentContentCatalog> logger, int maximumSessions = 8, int maximumLeases = 16, int maximumActiveDecoders = 2,
        DocumentFullPageCacheOptions? fullPageCacheOptions = null, IDocumentPageOverlayComposer? overlays = null, IManagementDiagnostics? management = null)
    {
        if (maximumSessions is < 1 or > 32 || maximumLeases is < 1 or > 32 || maximumActiveDecoders is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(maximumSessions));
        this.reader = reader; this.locations = locations; this.factory = factory; this.logger = logger;
        this.maximumSessions = maximumSessions; this.maximumLeases = maximumLeases; decoders = new(maximumActiveDecoders, maximumActiveDecoders);
        fullPages = new(fullPageCacheOptions);
        this.overlays = overlays; this.management = management;
    }

    /// <summary>Получает заимствование для представления без загрузки метаданных, страниц, содержимого браузера и байтов файлов.</summary>
    public async Task<DocumentViewLease> AcquireAsync(DocumentSessionKey key, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(key.Context); if (key.DocumentId <= 0) throw new ArgumentOutOfRangeException(nameof(key));
        while (true)
        {
            Task? retiring = null;
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(closed, this); token.ThrowIfCancellationRequested();
                if (!sessions.TryGetValue(key, out var session))
                {
                    if (sessions.Count >= maximumSessions) throw new DocumentContentException("Закройте одно из открытых окон документов.");
                    var renderer = new BoundedRenderer(factory(), decoders, lifetime.Token);
                    session = new(new DocumentContentCatalog(reader, locations, renderer, logger, fullPages, overlays, management), renderer); sessions.Add(key, session);
                }
                if (session.Retiring is { } cleanup) retiring = cleanup.Task;
                else
                {
                    if (session.Leases.Count >= maximumLeases) throw new DocumentContentException("Достигнут предел окон одного документа.");
                    var lease = new DocumentViewLease(this, key, session.Content, lifetime.Token); session.Leases.Add(lease); return lease;
                }
            }
            finally { gate.Release(); }
            // Выводимые из обращения записи учитываются в ограничении сеанса. Получение того же ключа ждёт, не блокируя другие окна.
            await retiring!.WaitAsync(token).ConfigureAwait(false);
        }
    }

    internal async ValueTask ReleaseAsync(DocumentViewLease lease)
    {
        Session? retiring = null;
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!sessions.TryGetValue(lease.Key, out var session) || !session.Leases.Remove(lease)) return;
            if (session.Leases.Count != 0) return;
            fullPages.Remove(lease.Key.Context, lease.Key.DocumentId);
            session.Retiring = new(TaskCreationOptions.RunContinuationsAsynchronously); retiring = session;
        }
        finally { gate.Release(); }
        if (retiring is null) return;
        Exception? failure = null;
        try { try { await retiring.Content.ReleaseDisplayAsync().ConfigureAwait(false); } finally { await retiring.Renderer.DisposeAsync().ConfigureAwait(false); } }
        catch (Exception error) { failure = error; }
        finally
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try { if (sessions.GetValueOrDefault(lease.Key) == retiring) sessions.Remove(lease.Key); }
            finally { gate.Release(); }
            if (failure is null) retiring.Retiring!.SetResult(); else retiring.Retiring!.SetException(failure);
        }
        // Наблюдаем ошибки через опубликованную задачу, которую также ждут параллельные получение и завершение работы.
        await retiring.Retiring!.Task.ConfigureAwait(false);
    }

    /// <summary>Отклоняет новые заимствования, отменяет всех потребителей и ожидает освобождения отрисовки; повторное освобождение безопасно.</summary>
    public ValueTask DisposeAsync() { lock (shutdownSync) return new(shutdown ??= ShutdownAsync()); }
    private async Task ShutdownAsync()
    {
        Session[] owned;
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            closed = true; owned = sessions.Values.ToArray(); sessions.Clear(); fullPages.Clear();
        }
        finally { gate.Release(); }
        // Обработчики отмены могут освободить аренду; не ждём их, удерживая регистрацию сеанса.
        var failures = new List<Exception>();
        try { await lifetime.CancelAsync().ConfigureAwait(false); } catch (Exception error) { failures.Add(error); }
        foreach (var session in owned)
            try
            {
                if (session.Retiring is { } cleanup) await cleanup.Task.ConfigureAwait(false);
                else { try { await session.Content.ReleaseDisplayAsync().ConfigureAwait(false); } finally { await session.Renderer.DisposeAsync().ConfigureAwait(false); } }
            }
            catch (Exception error) { failures.Add(error); }
        if (failures.Count > 0) throw new AggregateException("Document session cleanup failed.", failures);
    }

    private sealed class Session(DocumentContentCatalog content, IImagePageRenderer renderer)
    {
        internal DocumentContentCatalog Content { get; } = content; internal IImagePageRenderer Renderer { get; } = renderer;
        internal HashSet<DocumentViewLease> Leases { get; } = []; internal TaskCompletionSource? Retiring { get; set; }
    }

    /// <summary>Владеет одним средством отрисовки, заимствуя общий лимит выделения памяти и токен срока жизни реестра.</summary>
    private sealed class BoundedRenderer(IImagePageRenderer inner, SemaphoreSlim capacity, CancellationToken lifetime) : IImagePageRenderer, IImagePageCacheValidator, IImageRegionRenderer, IThumbnailImagePageRenderer
    {
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        {
            if (inner is not IThumbnailImagePageRenderer thumbnails) throw new DocumentContentException("Адаптер не поддерживает базовые миниатюры.");
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            await capacity.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                var frame = await thumbnails.RenderThumbnailAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, linked.Token).ConfigureAwait(false);
                if (frame.Purpose != PageRenderPurpose.Thumbnail) throw new InvalidDataException("Thumbnail layer policy was not acknowledged.");
                return frame;
            }
            finally { capacity.Release(); }
        }
        public async Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            await capacity.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                // Отменённый активный декодер может освободить место до выполнения ожидающего обработчика отмены.
                linked.Token.ThrowIfCancellationRequested();
                return await inner.RenderAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, linked.Token).ConfigureAwait(false);
            }
            finally { capacity.Release(); }
        }
        public ValueTask DisposeAsync() => inner.DisposeAsync();
        public async Task<PageFrame> RenderRegionAsync(DocumentImage image, int pageIndex, int width, int height, int quarterTurns,
            PageRenderRegion region, CancellationToken token)
        {
            if (inner is not IImageRegionRenderer regional) throw new DocumentContentException("Исходные детали недоступны для этого адаптера.");
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            await capacity.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                return await regional.RenderRegionAsync(image, pageIndex, width, height, quarterTurns, region, linked.Token).ConfigureAwait(false);
            }
            finally { capacity.Release(); }
        }
        public async Task<bool> IsSourceCurrentAsync(DocumentImage image, PageFrame cached, CancellationToken token)
        {
            if (inner is not IImagePageCacheValidator validator) return false;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            await capacity.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                linked.Token.ThrowIfCancellationRequested();
                return await validator.IsSourceCurrentAsync(image, cached, linked.Token).ConfigureAwait(false);
            }
            finally { capacity.Release(); }
        }
    }
}
