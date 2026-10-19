using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Отложенный просмотр отдельного содержимого по имени операции только для чтения с единственным собственным неизменным рабочим источником.</summary>
/// <remarks>Composition pins the explicit catalog context and owns this renderer before its borrowed B12 provider.
/// One active/eight waiting calls, two-minute overall deadline with caller cancellation; workers retain existing
/// job/time bounds. No full-page pixel cache, SQL, replication or canonical deletion. Full-page requests independently
/// check rights/image/property/pointer facts; thumbnails reuse the prepared immutable source. Caller owns the BGRA frame.</remarks>
public sealed class StandDocumentPageRenderer(StandDocumentSaveBoundary owner, SimulatorDocumentContext origin,
    ProcessEditingArtifactProvider artifacts, ILogger<StandDocumentPageRenderer> logger) : IImagePageRenderer, IThumbnailImagePageRenderer
{
    // One consumer owns source replacement and page tasks; disposal first cancels/drains this consumer.
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private IEditingArtifactLease? source;
    private DocumentImageMetadata? sourceImage;
    private StandEditingSource? binding;
    private int waiting, closing;
    // Every close caller observes the same complete drain, never a detached cleanup task.
    private readonly object shutdownSync = new();
    private Task? shutdown;

    /// <inheritdoc />
    public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight,
        int quarterTurns, CancellationToken cancellationToken)
        => RenderAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, cancellationToken, false);
    /// <inheritdoc />
    public Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight,
        int quarterTurns, CancellationToken cancellationToken)
        => RenderAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, cancellationToken, true);
    private async Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight,
        int quarterTurns, CancellationToken cancellationToken, bool thumbnail)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.ReadOrigin is not SimulatorDocumentContext capturedOrigin || capturedOrigin != origin)
            throw new PreviewException("Источник просмотра не относится к этому каталогу стенда.");
        if (image.ImageId <= 0 || image.DocumentId <= 0 || pageIndex < 0 || quarterTurns is < 0 or > 3 ||
            maxWidth is < 1 or > PageProtocol.MaxDimension || maxHeight is < 1 or > PageProtocol.MaxDimension)
            throw new ArgumentException("Invalid standalone page request.");
        if (Interlocked.Increment(ref waiting) > 9)
        { Interlocked.Decrement(ref waiting); throw new PreviewException("Очередь просмотра стенда заполнена."); }
        bool entered = false;
        using var deadline = new DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token, deadline.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (thumbnail && source is not null && sourceImage is { } loaded && loaded.ImageId == image.ImageId &&
                loaded.DocumentId == image.DocumentId && loaded.Pages == image.DeclaredPages && loaded.Bytes == image.DeclaredBytes && loaded.Format == image.Format)
            {
                // Это неизменяемое рабочее право удержания подготовлено при загрузке изображения. Декодирование миниатюры не
                // входит повторно в общий защищённый путь полной страницы и не опрашивает метаданные стенда для каждой видимой страницы.
                var native = source.NativePages[pageIndex];
                var preparedPage = new EditingPage(Guid.NewGuid(), source.Id, pageIndex, native, new(quarterTurns), native.Bounds);
                return await artifacts.RenderThumbnailAsync(source, preparedPage, maxWidth, maxHeight, linked.Token).ConfigureAwait(false);
            }
            var properties = await owner.ReadPropertiesAsync(origin, image.DocumentId, linked.Token).ConfigureAwait(false);
            var actual = await owner.ReadPageAsync(origin, image.DocumentId, image.ImageId, pageIndex, linked.Token).ConfigureAwait(false);
            if (properties is null || actual is null) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            if (actual.Image.Format != image.Format || actual.Image.Pages != image.DeclaredPages ||
                actual.Image.Bytes != image.DeclaredBytes || actual.StoredQuarterTurns != image.StoredQuarterTurns)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var copies = await ((IArchiveLocationProvider)owner).ReadAsync(origin, image.DocumentId, image.ImageId, linked.Token).ConfigureAwait(false);
            if (copies is null || copies.Count != 1 || image.ArchiveRoots is null || image.ArchiveRoots.Count != 1 ||
                !string.Equals(copies[0].Root, image.ArchiveRoots[0], OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var access = new DocumentEditingAccess(origin, actual.Image, properties);
            if (source is null || sourceImage != actual.Image)
            {
                await ReleaseSourceAsync().ConfigureAwait(false);
                var prepared = await artifacts.OpenSourceAsync(access, linked.Token).ConfigureAwait(false);
                bool transferred = false;
                try
                {
                    // OpenSource уже проверил каноническое владение и независимо вычислил хеш защищённой копии.
                    // Вторая полная проверка файла здесь без необходимости перечитала бы сжатый документ.
                    var captured = await owner.ReadEditingSourceBindingAsync(access, linked.Token).ConfigureAwait(false);
                    if (!string.Equals(prepared.Sha256, captured.Artifact.Sha256, StringComparison.OrdinalIgnoreCase) ||
                        !await owner.RecheckEditingSourceAsync(access, captured, linked.Token).ConfigureAwait(false))
                        throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                    source = prepared; sourceImage = actual.Image; binding = captured; transferred = true;
                }
                finally { if (!transferred) await prepared.DisposeAsync().ConfigureAwait(false); }
            }
            else if (!await owner.RecheckEditingSourceAsync(access, binding!, linked.Token).ConfigureAwait(false))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var geometry = source.NativePages[pageIndex];
            var page = new EditingPage(Guid.NewGuid(), source.Id, pageIndex, geometry, new(quarterTurns), geometry.Bounds);
            var frame = thumbnail
                ? await artifacts.RenderThumbnailAsync(source, page, maxWidth, maxHeight, linked.Token).ConfigureAwait(false)
                : await artifacts.RenderAsync(source, page, null, new EditingAnnotationView(), maxWidth, maxHeight, linked.Token).ConfigureAwait(false);
            if (!await owner.RecheckEditingSourceAsync(access, binding!, linked.Token).ConfigureAwait(false))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            linked.Token.ThrowIfCancellationRequested(); return frame;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || lifetime.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { throw new PreviewException("Время просмотра документа стенда истекло."); }
        catch (DocumentSaveOperationException error) when (error.Issue == DocumentSaveIssue.Denied)
        { throw new DocumentContentException("Доступ к изображению отозван."); }
        catch (DocumentSaveOperationException error) when (error.Issue == DocumentSaveIssue.Conflict)
        { throw new DocumentContentException("Изображение изменилось. Обновите список вариантов."); }
        catch (Exception error)
        {
            // Общее журналирование с запретом по умолчанию допускает только фиксированные операцию, исход и проверенный тип CLR.
            logger.LogWarning("Standalone preview failed with {ExceptionType}", error.GetType().Name);
            throw new PreviewException("Не удалось открыть текущую страницу документа стенда. Обновите список вариантов.");
        }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }

    /// <summary>Освобождает только рабочую копию данного просмотрщика; окончательное содержимое архива не удаляется.</summary>
    private async Task ReleaseSourceAsync()
    {
        if (source is null) return;
        var current = source;
        await current.DisposeAsync().ConfigureAwait(false);
        source = null; sourceImage = null; binding = null;
    }

    /// <summary>Отменяет собственную ограниченную отрисовку и дожидается её до освобождения источника; заимствованный поставщик остаётся у сборки зависимостей.</summary>
    public ValueTask DisposeAsync()
    {
        lock (shutdownSync) return new(shutdown ??= DrainAsync());
    }

    private async Task DrainAsync()
    {
        Interlocked.Exchange(ref closing, 1); lifetime.Cancel();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try { await ReleaseSourceAsync().ConfigureAwait(false); }
        finally { gate.Release(); }
    }
}
