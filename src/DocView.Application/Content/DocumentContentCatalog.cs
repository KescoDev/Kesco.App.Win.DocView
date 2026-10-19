using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Читает метаданные и точные версии изображения после повторной проверки полномочий зафиксированного источника документа.</summary>
public interface IDocumentContentReader
{
    /// <summary>Возвращает разрешённый ограниченный каталог, в том числе пустой; null означает недоступность источника или документа.</summary>
    Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token);
    /// <summary>Возвращает текущие метаданные и поворот точного изображения либо null после отзыва доступа или удаления.</summary>
    /// <remarks>Does not silently substitute the main image. PageIndex is zero-based; stored rotation is clockwise quarter turns.</remarks>
    Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int pageIndex, CancellationToken token);
}

/// <summary>Текущие точные сведения об изображении и сохранённый поворот одной страницы; не владеет потоками или неуправляемыми ресурсами.</summary>
public sealed record DocumentImagePage(DocumentImageMetadata Image, int StoredQuarterTurns);

/// <summary>Независимые от БД метаданные читаемой копии; локальность определяет настроенный адаптер, а не интерфейс приложения.</summary>
/// <remarks>Root is provider configuration, not a user-supplied filename. Only the file/renderer adapter resolves image naming.</remarks>
public sealed record ArchiveImageLocation(int ArchiveId, string Name, string Root, bool IsLocal);

/// <summary>Поиск в архиве только для чтения, намеренно отделённый от репликации.</summary>
public interface IArchiveLocationProvider
{
    /// <summary>Возвращает копии точного разрешённого изображения; null означает потерю полномочий, пустой набор — отсутствие зарегистрированных копий.</summary>
    Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token);
}

/// <summary>Явные результаты команды копирования; постановка в очередь не подтверждает существование физического файла.</summary>
public enum ArchiveCopyOutcome
{
    /// <summary>В месте назначения уже зарегистрировано содержимое; последующее защищённое чтение всё ещё обязано проверить его.</summary>
    Available,
    /// <summary>Рабочая или имитируемая очередь приняла запрос; завершение поступит отдельно.</summary>
    Queued,
    /// <summary>Репликация отключена либо нужная внешняя возможность недоступна.</summary>
    Unsupported,
    /// <summary>Источник, изображение или место назначения больше не разрешены.</summary>
    Denied
}

/// <summary>Интерфейс команды репликации; реализуется отдельно от перечисления копий и явно подменяется на стенде.</summary>
public interface IArchiveCopyRequester
{
    /// <summary>Повторно проверяет разрешение точных источника и назначения, затем запрашивает копию без синхронного опроса.</summary>
    /// <remarks>Caller owns the task. An uncertain response must not cause automatic resubmission.
    /// Queued completion is observed through notifications and a fresh authorized location read.</remarks>
    Task<ArchiveCopyOutcome> RequestAsync(DocumentReadContext context, int documentId, int imageId, int destinationArchiveId, CancellationToken token);
}

/// <summary>Безопасная ошибка содержимого для переносимого представления; сообщение не содержит путей и подробностей поставщика.</summary>
public sealed class DocumentContentException(string message) : Exception(message);

/// <summary>Согласует полные метаданные вариантов и отрисовку точного изображения без зависимостей от WPF, файловой системы и SQL.</summary>
/// <remarks>Called by content/viewport ViewModels on any context. Each caller owns its task, with propagated cancellation
/// and a 30-second deadline. Both full pages and thumbnails borrow an explicitly loaded, invalidatable display snapshot.
/// No implicit replication or write retry.
/// Renderer lifetime belongs to its composition/session owner. A returned BGRA frame transfers ownership to the caller.</remarks>
public sealed partial class DocumentContentCatalog(IDocumentContentReader reader, IArchiveLocationProvider locations,
    IImagePageRenderer renderer, ILogger<DocumentContentCatalog> logger, DocumentFullPageCache? fullPages = null,
    IDocumentPageOverlayComposer? overlays = null, IManagementDiagnostics? management = null)
{
    /// <summary>Заимствованный общий приёмник диагностики допуска миниатюр данного каталога в пределах окна; второй журнал не создаётся.</summary>
    public ILogger ThumbnailDiagnostics => logger;
    /// <summary>Верхняя граница каталога, проверяемая без незаметного отбрасывания старых версий.</summary>
    public const int MaximumVariants = 1024;
    /// <summary>Максимальное число корней копий, передаваемых ограниченному декодеру.</summary>
    public const int MaximumCopies = 16;

    /// <summary>Проверяет точный подготовленный идентификатор отображения и возвращает сохранённый поворот без обращения к БД.</summary>
    /// <remarks>Viewport consumers call this on visible pages only. Caller owns the finite task;
    /// no paths, bytes or live resources are returned.</remarks>
    public Task<DocumentImagePage> RevalidatePageAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex, CancellationToken token)
    {
        ValidateImage(expected, expected.DocumentId); if (pageIndex < 0) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        return Run("Content.CachedPage", ct =>
        {
            var prepared = PreparedDisplay(context, expected);
            var current = new DocumentImagePage(expected, prepared.Rotation(pageIndex));
            if (current is null) throw new DocumentContentException("Доступ к изображению отозван.");
            ValidateImage(current.Image, expected.DocumentId);
            if (current.Image != expected) throw new DocumentContentException("Изображение изменилось. Обновите список вариантов.");
            if (current.StoredQuarterTurns is < 0 or > 3) throw new InvalidDataException("Invalid stored rotation.");
            if (prepared.DisplayPageCount > 0 && pageIndex >= prepared.DisplayPageCount) throw new DocumentContentException("Страница отсутствует в выбранном изображении.");
            return Task.FromResult(current);
        }, token);
    }

    /// <summary>Загружает неизменные метаданные без байтов файла, поворотов всех страниц и предварительных миниатюр.</summary>
    public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        => Run("Content.Catalog", async ct =>
        {
            var result = await reader.ReadAsync(context, Positive(documentId), ct).ConfigureAwait(false);
            if (result is not null) { Validate(result, documentId); result = result with { Images = result.Images.ToArray() }; }
            return result;
        }, token);

    /// <summary>Использует снимок загрузки выбранного изображения и отрисовывает только запрошенную страницу без обращения к БД.</summary>
    /// <remarks>Missing/corrupt copy handling belongs to the decoder adapter. A stale revision fails before decoding;
    /// this method never replaces a selected old version with the current main image.
    /// Optional full-page caching also validates technical file evidence. Snapshot invalidation cancels late results.
    /// Disabled or unknown evidence always decodes. Thumbnail caching is separate.</remarks>
    public Task<PageFrame> RenderAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, CancellationToken token, DocumentRenderPurpose purpose = DocumentRenderPurpose.Page)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, purpose, compose: true);
    /// <summary>Отрисовывает начальную страницу из полного снимка отображения изображения.</summary>
    /// <remarks>Kept compatible with the thumbnail lane; all pages use the same explicit load lifetime.</remarks>
    public Task<PageFrame> RenderPreparedInitialPageAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, ThumbnailImageLoad prepared, CancellationToken token)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, DocumentRenderPurpose.Page, true, prepared: prepared);

    /// <summary>Накладывает уже загруженные слои отображения на неизменную сохранённую основу перед показом.</summary>
    /// <remarks>Only the thumbnail owner uses this split path; ordinary views call RenderAsync. Returned composite
    /// pixels must not enter a source-only cache. Explicit no-overlay simulations borrow the base unchanged;
    /// those callers still own the separate base authority checks.</remarks>
    public Task<PageFrame> ComposePageAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame source, CancellationToken token)
        => Run("Content.VisibleOverlays", async ct => {
            var prepared = PreparedDisplay(context,expected);
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct, prepared.Lifetime);
            ct = lifetime.Token;
            ct.ThrowIfCancellationRequested();
            if(prepared.Rotation(pageIndex) != expectedStoredQuarterTurns) throw new DocumentContentException("Поворот страницы изменился. Обновите документ.");
            var result = prepared.Overlays is { } layers ? await layers.ComposeAsync(pageIndex,viewQuarterTurns,expectedStoredQuarterTurns,source,ct).ConfigureAwait(false) : source;
            ct.ThrowIfCancellationRequested();
            return result;
        }, token);

    /// <summary>Возвращает только разрешённое представление файла для ограниченного кэша основы и предварительной загрузки; это не полная видимая страница.</summary>
    /// <remarks>Thumbnail purpose is base-only and never composes overlays. Full-page RenderAsync performs that
    /// step itself; cached file pixels remain independent of DB stamp changes. No source or DB write occurs.</remarks>
    public Task<PageFrame> RenderSourceAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, CancellationToken token, DocumentRenderPurpose purpose = DocumentRenderPurpose.Page)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, purpose, compose: false);

    /// <summary>Область исходного изображения в пределах срока жизни загруженного отображения; не попадает в кэш полных страниц независимо от переключателя.</summary>
    public Task<PageFrame> RenderRegionAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, PageRenderRegion region, CancellationToken token)
        => RenderCoreAsync(context, expected, pageIndex, width, height, viewQuarterTurns, token, DocumentRenderPurpose.Page, true, region);

    /// <summary>Сохраняет кэширование файла до изменяемых наложений, передавая точный отрисованный поворот в пределах единого срока.</summary>
    private Task<PageFrame> RenderCoreAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int width, int height, int viewQuarterTurns, CancellationToken token, DocumentRenderPurpose purpose, bool compose, PageRenderRegion? region = null,
        ThumbnailImageLoad? prepared = null)
    {
        ValidateImage(expected, expected.DocumentId);
        if (pageIndex < 0 || viewQuarterTurns is < 0 or > 3 || width is < 1 or > PageProtocol.MaxDimension || height is < 1 or > PageProtocol.MaxDimension || !Enum.IsDefined(purpose))
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        return Run(compose ? "Content.Page" : "Content.SourcePage", async ct =>
        {
            long generation = fullPages?.Generation ?? 0;
            var loaded = PreparedDisplay(context,expected);
            using var displayCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct,loaded.Lifetime);
            ct = displayCancellation.Token;
            var current = new DocumentImagePage(expected,loaded.Rotation(pageIndex));
            ct.ThrowIfCancellationRequested();
            if (current is null) throw new DocumentContentException("Изображение больше недоступно в выбранном контексте.");
            ValidateImage(current.Image, expected.DocumentId);
            if (current.Image != expected) throw new DocumentContentException("Изображение изменилось. Обновите список вариантов.");
            if (current.StoredQuarterTurns is < 0 or > 3) throw new InvalidDataException("Invalid stored rotation.");
            if (loaded.DisplayPageCount > 0 && pageIndex >= loaded.DisplayPageCount) throw new DocumentContentException("Страница отсутствует в выбранном изображении.");
            var image = loaded.Source with { StoredQuarterTurns = current.StoredQuarterTurns };
            int effectiveRotation = (viewQuarterTurns + current.StoredQuarterTurns) % 4;
            var cacheKey = new DocumentRenditionKey(context, expected, pageIndex, width, height, effectiveRotation);
            bool eligible = region is null && purpose == DocumentRenderPurpose.Page && fullPages?.Enabled == true && renderer is IImagePageCacheValidator;
            bool hit = false; PageFrame? frame = null;
            if (eligible && fullPages!.TryGet(cacheKey, generation, out var cached))
            {
                hit = await ((IImagePageCacheValidator)renderer).IsSourceCurrentAsync(image, cached!, ct).ConfigureAwait(false);
                if (hit) frame = cached; else fullPages.Remove(cacheKey);
            }
            frame ??= purpose == DocumentRenderPurpose.Thumbnail
                ? renderer is IThumbnailImagePageRenderer thumbnailRenderer
                    ? await thumbnailRenderer.RenderThumbnailAsync(image, pageIndex, width, height, effectiveRotation, ct).ConfigureAwait(false)
                    : throw new DocumentContentException("Адаптер не поддерживает базовые миниатюры.")
                : region is null ? await renderer.RenderAsync(image, pageIndex, width, height, effectiveRotation, ct).ConfigureAwait(false)
                : renderer is IImageRegionRenderer regional ? await regional.RenderRegionAsync(image, pageIndex, width, height, effectiveRotation, region, ct).ConfigureAwait(false)
                : throw new DocumentContentException("Просмотр исходных деталей недоступен для этого адаптера.");
            ct.ThrowIfCancellationRequested();
            if (frame.PageCount <= pageIndex || frame.Width < 1 || frame.Height < 1 || frame.Width > width || frame.Height > height
                || (long)frame.Width * frame.Height > PageProtocol.MaxPixels || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
                throw new InvalidDataException("Invalid content frame.");
            if (purpose == DocumentRenderPurpose.Thumbnail && frame.Purpose != PageRenderPurpose.Thumbnail)
                throw new InvalidDataException("Layered frame cannot enter a base-only thumbnail path.");
            if (frame.SourceGeometry is { } geometry)
            {
                geometry.Validate();
                if (geometry.PageIndex != pageIndex || geometry.QuarterTurns != effectiveRotation ||
                    geometry.Space != (expected.Format == "PDF" ? "PdfPoints" : "Pixels"))
                    throw new InvalidDataException("Invalid content source geometry.");
            }
            ct.ThrowIfCancellationRequested();
            loaded.ObservePageCount(frame.PageCount);
            PageFrame result = frame;
            if(compose && purpose == DocumentRenderPurpose.Page && loaded.Overlays is { } layers)
                result = await layers.ComposeAsync(pageIndex,viewQuarterTurns,current.StoredQuarterTurns,frame,ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (eligible && !hit) fullPages!.Put(cacheKey, frame, generation);
            logger.LogDebug("Content full-page cache outcome {CacheOutcome}; page {PageIndex}", eligible ? hit ? "Hit" : "Miss" : "DisabledOrUnsupported", pageIndex);
            return result;
        }, token);
    }

    /// <summary>Отклоняет повреждённые междокументные идентификаторы и слишком большие каталоги, сохраняя диагностику отсутствия основного изображения.</summary>
    public static void Validate(DocumentContentSnapshot snapshot, int documentId)
    {
        if (snapshot.DocumentId != Positive(documentId) || snapshot.MainImageId is <= 0 || snapshot.Images.Count > MaximumVariants
            || snapshot.Images.Select(x => x.ImageId).Distinct().Count() != snapshot.Images.Count) throw new InvalidDataException("Invalid content catalog.");
        foreach (var image in snapshot.Images) ValidateImage(image, documentId);
    }

    /// <summary>Проверяет ограничения метаданных независимо от конкретного поставщика и представления.</summary>
    internal static void ValidateImage(DocumentImageMetadata image, int documentId)
    {
        if (image.DocumentId != Positive(documentId) || image.ImageId <= 0 || image.SavedBy <= 0 || image.ModifiedBy <= 0
            || image.OriginalStorageId < 0 || image.StorageModifiedBy <= 0 || image.Pages < 0 || image.Bytes < 0 || image.PrintedFormId is <= 0
            || image.Format is not ("TIF" or "PDF")) throw new InvalidDataException("Invalid image metadata.");
    }
    private static int Positive(int id) => id > 0 ? id : throw new ArgumentOutOfRangeException(nameof(id));
    /// <summary>Управляет отменой зависимости по сроку и безопасным замером операции; обработчикам не требуется диспетчер интерфейса.</summary>
    private async Task<T> Run<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); using var deadline = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        using var measured = new ManagementOperationSpan(management, operation, "ContentPipeline");
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = ManagementOperationSpan.CurrentId!.Value, ["Operation"] = operation });
        var elapsed = Stopwatch.StartNew(); var outcome = "Failed"; logger.LogInformation("Content operation started");
        try { var result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested(); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new DocumentContentException("Время ожидания содержимого истекло."); }
        catch (Exception error) { logger.LogError(error, "Content operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { measured.End(outcome == "Completed" ? OperationOutcome.Success : outcome == "Cancelled" ? OperationOutcome.Cancelled : outcome == "TimedOut" ? OperationOutcome.Timeout : OperationOutcome.Error); logger.LogInformation("Content operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, elapsed.ElapsedMilliseconds); }
    }
}
