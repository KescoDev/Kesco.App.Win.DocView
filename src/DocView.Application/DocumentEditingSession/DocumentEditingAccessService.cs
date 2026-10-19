using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Зафиксированное разрешённое исходное состояние редактирования изображения; само обладание снимком не даёт будущего права записи.</summary>
public sealed record DocumentEditingAccess(DocumentReadContext Origin, DocumentImageMetadata Image, DocumentPropertySnapshot Properties);

/// <summary>Текущая доступность редактирования, выделенная отдельно, чтобы отзыв доступа не путался с конфликтом источника.</summary>
public enum DocumentEditingAvailability
{
    /// <summary>Версия источника и текущие условия записи разрешают закрытое физическое редактирование.</summary>
    Available,
    /// <summary>Источник или необходимая возможность записи недоступны; потребители должны скрыть пиксели источника.</summary>
    Denied,
    /// <summary>Зафиксированные сведения изображения или документа изменились; сохранить черновик и потребовать явной сверки.</summary>
    Conflict,
    /// <summary>Текущая подпись изображения или последующая подпись формы запрещает физическое редактирование.</summary>
    SignedReadOnly
}

/// <summary>Результат доступности; только Available содержит свежее исходное состояние точного источника, но не серверное разрешение сохранения.</summary>
public sealed record DocumentEditingAccessCheck(DocumentEditingAvailability Availability, DocumentEditingAccess? Access = null);

/// <summary>Проверки текущих прав, подписей и версии источника, отдельные от состояния страниц и технических рабочих файлов.</summary>
/// <remarks>Called by the future owned editing session before source preparation and each accepted destructive
/// operation. B11 property service supplies exact-origin capability/signatures; content reader supplies the whole
/// actual image revision. Source client forbids physical editing with any image signature, including 101; later
/// electronic-form signatures also forbid changing their image. Recheck is not the atomic server save CAS promised
/// only by a separately validated B13 capability. No WPF, paths or streams enter this service.</remarks>
public sealed class DocumentEditingAccessService(DocumentPropertyService properties, IDocumentContentReader content,
    ILogger<DocumentEditingAccessService> logger, TimeSpan? timeout = null)
{
    private readonly TimeSpan deadline = Valid(timeout ?? TimeSpan.FromSeconds(10));
    /// <summary>Читает разреженные повороты без повторения уже зафиксированной проверки полномочий редактирования.</summary>
    internal Task<IReadOnlyDictionary<int, int>> ReadThumbnailRotationsAsync(DocumentEditingAccess access, IReadOnlyList<int> pages, CancellationToken token)
        => content is IDocumentPageRotationReader rotations ? rotations.ReadRotationsAsync(access.Image.ImageId, pages, token)
            : throw new NotSupportedException("Batch rotation provider is required.");
    internal async Task<IReadOnlyDictionary<int,int>> ReadDisplayRotationsAsync(DocumentEditingAccess access,CancellationToken token)
    {
        if(content is IDocumentImageRotationReader imageReader) return await imageReader.ReadImageRotationsAsync(access.Origin,access.Image,token).ConfigureAwait(false);
        var result = new Dictionary<int,int>();
        foreach(var chunk in Enumerable.Range(0,access.Image.Pages).Chunk(ThumbnailImageLoad.MaximumBatch))
            foreach(var row in await ReadThumbnailRotationsAsync(access,chunk,token).ConfigureAwait(false)) result.Add(row.Key,row.Value);
        return result;
    }
    private static TimeSpan Valid(TimeSpan value) => value > TimeSpan.Zero && value <= TimeSpan.FromMinutes(2)
        ? value : throw new ArgumentOutOfRangeException(nameof(value));

    /// <summary>Фиксирует точное текущее исходное состояние либо отклоняет устаревший, недоступный или подписанный источник без подготовки файлов.</summary>
    /// <remarks>May run on any context; does not capture a Dispatcher. Caller owns the task and token.
    /// A finite dependency deadline returns a safe content error; user cancellation propagates.</remarks>
    public Task<DocumentEditingAccessCheck> ReadAsync(DocumentReadContext origin, DocumentImageMetadata expected, CancellationToken token)
        => ReadCoreAsync(origin, expected, null, token);

    /// <summary>Повторно проверяет версии всего документа и изображения перед принятием следующей операции редактирования.</summary>
    /// <remarks>Unavailable results preserve the existing draft but prohibit new mutations; the presentation owner must
    /// display conflict/revocation and never replace the draft with newly read content automatically.</remarks>
    public Task<DocumentEditingAccessCheck> RecheckAsync(DocumentEditingAccess expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return ReadCoreAsync(expected.Origin, expected.Image, expected.Properties, token);
    }

    // Nonmutating inspection/render admission only. The session performs the full
    // fresh recheck after the inspection/render before publishing any new result.
    internal Task<DocumentEditingAccessCheck> RecheckForPreviewAsync(DocumentEditingAccess expected, CancellationToken token)
        => ReadCoreAsync(expected.Origin, expected.Image, expected.Properties, token, confirmProperties: false);

    // At publication, read content first and property/permission facts last. Together
    // with preview admission this brackets all native work with two property reads.
    internal Task<DocumentEditingAccessCheck> RecheckPreviewPublicationAsync(DocumentEditingAccess expected, CancellationToken token)
        => ReadCoreAsync(expected.Origin, expected.Image, expected.Properties, token, confirmProperties: false, contentFirst: true);

    /// <summary>Читает независимые сведения о полномочиях и содержимом, проверяя согласованность идентификаторов перед предоставлением редактирования.</summary>
    private async Task<DocumentEditingAccessCheck> ReadCoreAsync(DocumentReadContext origin, DocumentImageMetadata expected,
        DocumentPropertySnapshot? expectedProperties, CancellationToken token, bool confirmProperties = true, bool contentFirst = false)
    {
        ArgumentNullException.ThrowIfNull(origin); ArgumentNullException.ThrowIfNull(expected);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expected.DocumentId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expected.ImageId);
        if (expected.Pages <= 0 || expected.Bytes <= 0 || expected.Format is not ("PDF" or "TIF")) throw new ArgumentException("Invalid editing source metadata.", nameof(expected));
        token.ThrowIfCancellationRequested(); using var limit = new DocView.Application.DatabaseAwareDeadline(deadline);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var operation = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = operation,
            ["Operation"] = "Editing.CheckAccess",
            ["DocumentId"] = expected.DocumentId,
            ["ImageId"] = expected.ImageId
        });
        logger.LogDebug("Editing access check started for document {DocumentId} image {ImageId}", expected.DocumentId, expected.ImageId);
        try
        {
            var catalog = contentFirst ? await content.ReadAsync(origin, expected.DocumentId, linked.Token).ConfigureAwait(false) : null;
            var current = await properties.ReadAsync(origin, expected.DocumentId, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (current is null || current.AllowedFields != DocumentPropertyFields.All)
            { outcome = "Denied"; return new(DocumentEditingAvailability.Denied); }
            if (current.Signatures.Any(signature => signature.ImageId == expected.ImageId ||
                signature.ImageId is null && signature.SignedAt > expected.ModifiedAt))
            { outcome = "SignedReadOnly"; return new(DocumentEditingAvailability.SignedReadOnly); }
            if (expectedProperties is not null && !expectedProperties.HasSameRevision(current))
            { outcome = "Conflict"; return new(DocumentEditingAvailability.Conflict); }
            if (!contentFirst) catalog = await content.ReadAsync(origin, expected.DocumentId, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (catalog is null) { outcome = "Denied"; return new(DocumentEditingAvailability.Denied); }
            if (catalog.DocumentId != expected.DocumentId || catalog.Images.Count > DocumentContentCatalog.MaximumVariants ||
                catalog.Images.Any(image => image.DocumentId != expected.DocumentId) ||
                catalog.Images.Select(image => image.ImageId).Distinct().Count() != catalog.Images.Count)
                throw new InvalidDataException("Inconsistent editing source catalog.");
            if (catalog.Images.SingleOrDefault(image => image.ImageId == expected.ImageId) != expected)
            { outcome = "Conflict"; return new(DocumentEditingAvailability.Conflict); }
            if (!confirmProperties)
            { outcome = "Available"; return new(DocumentEditingAvailability.Available, new(origin, expected, current)); }
            // Второе независимое чтение сведений закрывает окно проверки уже завершённого изменения.
            // Сохранению всё равно нужна собственная возможность атомарной замены для гонок после возврата этой проверки.
            var confirmed = await properties.ReadAsync(origin, expected.DocumentId, linked.Token).ConfigureAwait(false);
            if (confirmed is null || confirmed.AllowedFields != DocumentPropertyFields.All)
            { outcome = "Denied"; return new(DocumentEditingAvailability.Denied); }
            if (!current.HasSameRevision(confirmed)) { outcome = "Conflict"; return new(DocumentEditingAvailability.Conflict); }
            outcome = "Available"; return new(DocumentEditingAvailability.Available, new(origin, expected, confirmed));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Время проверки возможности редактирования истекло."); }
        catch (DocumentContentException) { outcome = "Unavailable"; throw; }
        catch (Exception error)
        {
            logger.LogWarning("Editing access check failed with {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось проверить возможность редактирования изображения.");
        }
        finally { logger.LogInformation("Editing access check ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
