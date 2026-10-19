using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Simulation;

/// <summary>Явный искусственный адаптер содержимого, каталога и копий стенда; рабочие файлы не ищет и не меняет.</summary>
/// <remarks>Composition supplies a captured-origin authorization callback, reused for every metadata/copy read.
/// The fixture owns only immutable metadata and virtual copy roots. CompleteCopy is an explicit test event,
/// never a timer or claim of production replication compatibility.</remarks>
public sealed class SimulatedDocumentContent(Func<DocumentReadContext, int, CancellationToken, Task<bool>> authorize)
    : IDocumentContentReader, IArchiveLocationProvider, IArchiveCopyRequester, IElectronicFormReader, IDocumentPageRotationReader
{
    // Protects fixture revisions, rotations and explicit copy-completion publication as one snapshot.
    private readonly object sync = new();
    private readonly Dictionary<int, DocumentContentSnapshot> documents = [];
    private readonly Dictionary<(int Image, int Page), int> rotations = [];
    private readonly HashSet<int> completedCopies = [];
    private readonly HashSet<int> pendingCopies = [];

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int imageId, IReadOnlyList<int> pages, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (imageId <= 0 || pages.Count > ThumbnailImageLoad.MaximumBatch || pages.Any(x => x < 0)) throw new ArgumentException("Invalid rotation batch.");
        lock (sync) return Task.FromResult<IReadOnlyDictionary<int, int>>(pages.Distinct().ToDictionary(x => x, x => rotations.GetValueOrDefault((imageId, x))));
    }

    /// <summary>Заменяет метаданные искусственного документа без обхода независимого обработчика проверки доступа.</summary>
    public void Set(DocumentContentSnapshot snapshot)
    { DocumentContentCatalog.Validate(snapshot, snapshot.DocumentId); lock (sync) documents[snapshot.DocumentId] = snapshot with { Images = snapshot.Images.ToArray() }; }
    /// <summary>Публикует сохранённый поворот страницы для сценариев внешнего изменения; соответствующее событие представления отдельно вызывает тест.</summary>
    public void SetRotation(int imageId, int page, int quarterTurns)
    { if (imageId <= 0 || page < 0 || quarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(imageId)); lock (sync) rotations[(imageId, page)] = quarterTurns; }
    /// <summary>Завершает только ранее поставленную в очередь искусственную копию; файловая система и импортированная БД не меняются.</summary>
    public bool CompleteCopy(int imageId) { lock (sync) { if (!pendingCopies.Remove(imageId)) return false; completedCopies.Add(imageId); return true; } }
    /// <summary>Явное действие стенда завершает ожидающие виртуальные копии и возвращает идентификаторы документов для воспроизведения настоящих уведомлений.</summary>
    public IReadOnlyList<int> CompletePendingCopies()
    {
        lock (sync)
        {
            var affected = documents.Values.Where(x => x.Images.Any(image => pendingCopies.Contains(image.ImageId))).Select(x => x.DocumentId).Distinct().ToArray();
            completedCopies.UnionWith(pendingCopies); pendingCopies.Clear(); return affected;
        }
    }

    /// <summary>Возвращает явное наличие искусственных электронных данных без рабочего URL; переход разрешён только явно настроенному запасному маршруту имитатора.</summary>
    public async Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token)
    {
        var snapshot = await ReadAsync(context, documentId, token).ConfigureAwait(false);
        return snapshot is null ? null : new(documentId, 1, snapshot.HasElectronicData, snapshot.Images.Count > 0, "");
    }

    /// <inheritdoc />
    public async Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); if (!await authorize(context, documentId, token).ConfigureAwait(false)) return null;
        token.ThrowIfCancellationRequested(); lock (sync)
        {
            if (!documents.TryGetValue(documentId, out var snapshot))
            {
                // Постоянные явные демонстрационные версии; фактическая точность файлов и кодека проверяется отдельно на наборе примеров отрисовки.
                int first = checked(documentId * 10); var date = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
                DocumentImageMetadata Image(int id, int days, int? printed = null) => new(id, documentId, date.AddDays(days), 1, date, 1,
                    printed is null ? 1 : 0, date, 1, "PDF", 3, 1000, printed, printed is null ? "" : "Тестовая печатная форма");
                snapshot = new(documentId, first, true, [Image(first, -1), Image(first + 1, -2), Image(first + 2, 0, 1)]);
                documents[documentId] = snapshot;
            }
            return snapshot with { Images = snapshot.Images.ToArray() };
        }
    }

    /// <inheritdoc />
    public async Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int pageIndex, CancellationToken token)
    {
        var snapshot = await ReadAsync(context, documentId, token).ConfigureAwait(false);
        var image = snapshot?.Images.SingleOrDefault(x => x.ImageId == imageId); if (image is null) return null;
        lock (sync) return new(image, rotations.GetValueOrDefault((imageId, pageIndex)));
    }

    /// <inheritdoc />
    async Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
    {
        if (await ReadPageAsync(context, documentId, imageId, 0, token).ConfigureAwait(false) is null) return null;
        lock (sync) return completedCopies.Contains(imageId)
            ? [new(1, "Synthetic original", "simulated://original", false), new(2, "Synthetic local", "simulated://local", true)]
            : [new(1, "Synthetic original", "simulated://original", false)];
    }

    /// <inheritdoc />
    public async Task<ArchiveCopyOutcome> RequestAsync(DocumentReadContext context, int documentId, int imageId, int destinationArchiveId, CancellationToken token)
    {
        if (destinationArchiveId != 2 || await ReadPageAsync(context, documentId, imageId, 0, token).ConfigureAwait(false) is null) return ArchiveCopyOutcome.Denied;
        token.ThrowIfCancellationRequested(); lock (sync)
        {
            if (completedCopies.Contains(imageId)) return ArchiveCopyOutcome.Available;
            pendingCopies.Add(imageId); return ArchiveCopyOutcome.Queued;
        }
    }
}

/// <summary>Ограниченная отрисовка искусственных данных только CPU, явно используемая демонстрационным интерфейсом; не заявляет точность PDF/TIFF.</summary>
/// <remarks>Composition owns/disposes it after view requests drain. Pixels transfer to the caller. One active computation,
/// cancellable queued requests and owned CPU tasks prevent blocking the UI or unbounded parallel buffer allocation.</remarks>
public sealed class SimulatedContentRenderer : IImagePageRenderer, IThumbnailImagePageRenderer
{
    private readonly bool holdRenderingUntilCancelled;
    private readonly Action? renderingHeld;
    /// <summary>Создаёт демонстрационное средство отрисовки, при необходимости удерживая отменяемый запрос для контролируемых сценариев завершения.</summary>
    /// <remarks>The hold uses an uncompleted task, without polling or a timer. Its owning request/session must cancel it.
    /// The callback signals entry for deterministic test observation; this adapter is never the production codec.</remarks>
    public SimulatedContentRenderer(bool holdRenderingUntilCancelled = false, Action? renderingHeld = null)
    { this.holdRenderingUntilCancelled = holdRenderingUntilCancelled; this.renderingHeld = renderingHeld; }
    // Bounds synthetic pixel allocation/CPU work to one active frame.
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private bool disposed;
    /// <inheritdoc />
    public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        => (await RenderAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, token).ConfigureAwait(false)) with { Purpose = PageRenderPurpose.Thumbnail };
    /// <inheritdoc />
    public async Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        await gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pageIndex < 0 || pageIndex >= image.DeclaredPages || quarterTurns is < 0 or > 3) throw new PreviewException("Синтетическая страница отсутствует.");
            PageProtocol.Validate(new("synthetic.pdf", pageIndex, maxWidth, maxHeight, quarterTurns));
            if (holdRenderingUntilCancelled)
            {
                renderingHeld?.Invoke();
                await new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task.WaitAsync(linked.Token).ConfigureAwait(false);
            }
            return await Task.Run(() =>
            {
                var size = quarterTurns % 2 == 0 ? PageProtocol.Fit(600, 800, maxWidth, maxHeight) : PageProtocol.Fit(800, 600, maxWidth, maxHeight);
                var pixels = new byte[checked(size.Width * size.Height * 4)]; byte accent = (byte)(80 + (image.ImageId % 3) * 60);
                for (int y = 0; y < size.Height; y++)
                {
                    linked.Token.ThrowIfCancellationRequested();
                    for (int x = 0; x < size.Width; x++)
                    {
                        int offset = (y * size.Width + x) * 4; bool line = y % 80 < 8 || x % 120 < 4;
                        pixels[offset] = line ? accent : (byte)245; pixels[offset + 1] = line ? (byte)(100 + pageIndex % 3 * 40) : (byte)245;
                        pixels[offset + 2] = line ? (byte)180 : (byte)245; pixels[offset + 3] = 255;
                    }
                }
                return new PageFrame(image.DeclaredPages, size.Width, size.Height, pixels, 0);
            }, linked.Token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
    /// <summary>Отменяет активную и ожидающую работу и дожидается активного владельца CPU; заимствованные кадры остаются управляемыми ресурсами вызывающей стороны.</summary>
    public async ValueTask DisposeAsync() { if (disposed) return; disposed = true; lifetime.Cancel(); await gate.WaitAsync().ConfigureAwait(false); gate.Release(); }
}
