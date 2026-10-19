using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Чтение определений штампов конкретного изображения; поставщик сохраняет исходную серверную функцию разрешений.</summary>
public interface IDocumentStampCatalogReader
{
    /// <summary>Возвращает не более MaximumDefinitions и одного признака переполнения; байты оформления не создаются.</summary>
    /// <remarks>Provider checks actual image/document membership and exact-origin write access. It owns connection/
    /// reader lifetime through DataAccess. Caller owns the cancellable task and finite deadline; no mutation occurs.</remarks>
    Task<IReadOnlyList<DocumentStampDefinition>> ReadDefinitionsAsync(DocumentSignatureScope scope, CancellationToken token);
    /// <summary>Читает одно определение и не более MaximumAppearanceBytes его закодированного оформления с текущими правами данного изображения.</summary>
    /// <remarks>Null means unavailable. Missing/oversized bytes remain null with their metadata, so the workflow
    /// reports an explicit appearance error. Returned managed bytes transfer to the caller, are immutable by
    /// contract, never logged, and must be decoded only by the isolated imaging adapter.</remarks>
    Task<DocumentStampAppearanceSource?> ReadAppearanceAsync(DocumentSignatureScope scope, int stampId, CancellationToken token);
}

/// <summary>Отличает проверку текущего выбора от потери доступа и устаревшего контекста размещения.</summary>
public enum DocumentStampReviewOutcome
{
    /// <summary>Определения прочитаны между совпадающими текущими проверками подписания; окончательная фиксация всё ещё требует перепроверки.</summary>
    Available,
    /// <summary>Точный источник, изображение или обязательный доступ записи больше недоступны.</summary>
    Denied,
    /// <summary>Содержимое, подписи или полномочия изменились относительно зафиксированного контекста размещения.</summary>
    Conflict
}

/// <summary>Ограниченное неизменное состояние выбора; отключённые определения сохраняют исходное объяснение требуемого согласования.</summary>
public sealed record DocumentStampChoiceReview(DocumentSignatureSnapshot Baseline, ImmutableArray<DocumentStampDefinition> Definitions);
/// <summary>Отклонённое чтение не раскрывает неполный список определений и устаревшие закрытые названия.</summary>
public sealed record DocumentStampReviewResult(DocumentStampReviewOutcome Outcome, DocumentStampChoiceReview? Review = null);
/// <summary>Передача поставщиком одного выбранного определения; без декодера, пути файла и устойчивых полномочий подписания.</summary>
public sealed record DocumentStampAppearanceSource(DocumentStampDefinition Definition, byte[]? Encoded);
/// <summary>Текущий источник просмотра размещения; вызывающая сторона владеет неизменной закодированной памятью и освобождает её при закрытии просмотра.</summary>
/// <remarks>Contains private bitmap data, never diagnostic values. Retain exact bytes for later definition-change
/// checks at commit; neither this review nor a successful decode is a saved image/signature receipt.</remarks>
public sealed record DocumentStampAppearance(DocumentSignatureSnapshot Baseline, DocumentStampDefinition Definition, ReadOnlyMemory<byte> Encoded);
/// <summary>Отказ и конфликт чтения не раскрывают оформление; Available всё ещё требует ограниченного декодирования средствами формата.</summary>
public sealed record DocumentStampAppearanceResult(DocumentStampReviewOutcome Outcome, DocumentStampAppearance? Appearance = null);

/// <summary>Операция выбора штампа, отдельная от физического редактора и окончательной вставки подписи.</summary>
/// <remarks>Used by the future portable stamp chooser with its captured real-image signing review. Signed images
/// may still allow a stamp; the physical-edit signed-source prohibition is not applied here. Reads preserve
/// original server ACL/approval behavior and recheck B11 content/capability before publication. Only a selected
/// definition transfers bounded private bytes. No file/DB writes, substitute-actor override, polling or implicit signing. Caller serializes chooser requests
/// and observes each task; this service runs without a UI context, with a cumulative finite deadline.</remarks>
public sealed class DocumentStampCatalogService(DocumentSignatureService signatures, IDocumentStampCatalogReader reader,
    ILogger<DocumentStampCatalogService> logger, TimeSpan? timeout = null)
{
    /// <summary>Жёсткий предел метаданных выбора; дополнительная строка поставщика сигнализирует переполнение, а не скрывает варианты незаметно.</summary>
    public const int MaximumDefinitions = 4096;
    /// <summary>Максимум закодированных байтов выбранного штампа; декодированные размеры требуют отдельного ограничения рабочего процесса.</summary>
    public const int MaximumAppearanceBytes = StampBitmapProtocol.MaximumEncodedBytes;
    private readonly TimeSpan deadline = Valid(timeout ?? TimeSpan.FromSeconds(30));
    private static TimeSpan Valid(TimeSpan value) => value > TimeSpan.Zero && value <= TimeSpan.FromMinutes(2)
        ? value : throw new ArgumentOutOfRangeException(nameof(value));

    /// <summary>Читает определения только для неизменной текущей проверки реального изображения; отказ и конфликт не выдают данных.</summary>
    /// <remarks>No transaction or write is initiated. User cancellation propagates; deadline/provider/data errors
    /// become safe failures without raw SQL, captions, required employee names or opaque revision values.</remarks>
    public async Task<DocumentStampReviewResult> ReadAsync(DocumentSignatureSnapshot expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.Scope.ImageId is not > 0 || expected.Scope.DocumentId <= 0) throw new ArgumentException("A stored image is required.", nameof(expected));
        token.ThrowIfCancellationRequested();
        using var limit = new DocView.Application.DatabaseAwareDeadline(deadline);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; int count = 0;
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Stamp.Definitions",
            ["DocumentId"] = expected.Scope.DocumentId,
            ["ImageId"] = expected.Scope.ImageId.Value
        });
        logger.LogDebug("Stamp definition review started");
        DocumentStampReviewResult Refused(DocumentStampReviewOutcome value) { outcome = value.ToString(); return new(value); }
        try
        {
            if (!expected.CanAdd(DocumentSignatureKind.Stamp)) return Refused(DocumentStampReviewOutcome.Denied);
            var before = await signatures.ReadAsync(expected.Scope, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (before?.CanAdd(DocumentSignatureKind.Stamp) != true) return Refused(DocumentStampReviewOutcome.Denied);
            if (!expected.HasSameRevision(before)) return Refused(DocumentStampReviewOutcome.Conflict);
            var definitions = await reader.ReadDefinitionsAsync(expected.Scope, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (definitions is null || definitions.Count > MaximumDefinitions || definitions.Any(item => !ValidDefinition(item)) ||
                definitions.Select(item => item.Id).Distinct().Count() != definitions.Count)
                throw new InvalidDataException("Invalid stamp definition review.");
            var captured = definitions.ToImmutableArray();
            var after = await signatures.ReadAsync(expected.Scope, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (after?.CanAdd(DocumentSignatureKind.Stamp) != true) return Refused(DocumentStampReviewOutcome.Denied);
            if (!expected.HasSameRevision(after)) return Refused(DocumentStampReviewOutcome.Conflict);
            count = captured.Length; outcome = "Available";
            return new(DocumentStampReviewOutcome.Available, new(after, captured));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Превышено время загрузки списка штампов."); }
        catch (Exception error)
        {
            logger.LogWarning("Stamp definition review failed with {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось загрузить список доступных штампов. Обновите документ.");
        }
        finally { logger.LogInformation("Stamp definition review ended {Outcome}; {Count} rows in {ElapsedMs} ms", outcome, count, watch.ElapsedMilliseconds); }
    }

    /// <summary>Загружает только выбранное разрешённое оформление и отклоняет изменение выбора, содержимого или полномочий до возврата закрытых байтов.</summary>
    /// <remarks>Called and awaited by the placement preview, serialized by its owner. One cumulative deadline
    /// includes fresh B11 checks, the selected bounded blob and final definition metadata read. No native codec
    /// runs here, no global bitmap cache is populated and no database write occurs. Caller cancellation propagates;
    /// all returned memory remains immutable. Repeated reads may overlap only if the owning chooser permits them.</remarks>
    public async Task<DocumentStampAppearanceResult> ReadAppearanceAsync(DocumentStampChoiceReview expected, int stampId, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stampId);
        if (expected.Baseline.Scope.ImageId is not > 0 || expected.Definitions.IsDefault || expected.Definitions.Length > MaximumDefinitions ||
            expected.Definitions.Any(item => !ValidDefinition(item)) || expected.Definitions.Select(item => item.Id).Distinct().Count() != expected.Definitions.Length)
            throw new ArgumentException("Invalid stamp choice review.", nameof(expected));
        var selected = expected.Definitions.SingleOrDefault(item => item.Id == stampId);
        token.ThrowIfCancellationRequested(); using var limit = new DocView.Application.DatabaseAwareDeadline(deadline);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; int bytes = 0;
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Stamp.Appearance",
            ["DocumentId"] = expected.Baseline.Scope.DocumentId,
            ["ImageId"] = expected.Baseline.Scope.ImageId.Value
        });
        logger.LogDebug("Selected stamp appearance read started");
        DocumentStampAppearanceResult Refused(DocumentStampReviewOutcome value) { outcome = value.ToString(); return new(value); }
        try
        {
            if (!ValidDefinition(selected) || selected!.CanPlace != true || !expected.Baseline.CanAdd(DocumentSignatureKind.Stamp))
                return Refused(DocumentStampReviewOutcome.Denied);
            var before = await signatures.ReadAsync(expected.Baseline.Scope, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (before?.CanAdd(DocumentSignatureKind.Stamp) != true) return Refused(DocumentStampReviewOutcome.Denied);
            if (!expected.Baseline.HasSameRevision(before)) return Refused(DocumentStampReviewOutcome.Conflict);
            var source = await reader.ReadAppearanceAsync(expected.Baseline.Scope, stampId, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (source is null) return Refused(DocumentStampReviewOutcome.Denied);
            if (!ValidDefinition(source.Definition) || source.Definition.Id != stampId) throw new InvalidDataException("Invalid stamp appearance identity.");
            if (!source.Definition.CanPlace) return Refused(DocumentStampReviewOutcome.Denied);
            if (source.Definition != selected) return Refused(DocumentStampReviewOutcome.Conflict);
            if (source.Encoded is not { Length: > 0 and <= MaximumAppearanceBytes } encoded || encoded.LongLength != source.Definition.ImageBytes)
                throw new InvalidDataException("Missing or oversized stamp appearance.");
            var refreshed = await ReadAsync(expected.Baseline, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (refreshed.Outcome != DocumentStampReviewOutcome.Available) return Refused(refreshed.Outcome);
            var current = refreshed.Review!.Definitions.SingleOrDefault(item => item.Id == stampId);
            if (current?.CanPlace != true) return Refused(DocumentStampReviewOutcome.Denied);
            if (current != selected) return Refused(DocumentStampReviewOutcome.Conflict);
            bytes = encoded.Length; outcome = "Available";
            return new(DocumentStampReviewOutcome.Available, new(refreshed.Review.Baseline, current, encoded));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Превышено время загрузки рисунка штампа."); }
        catch (Exception error)
        {
            logger.LogWarning("Selected stamp appearance read failed with {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось загрузить рисунок штампа. Обновите список или выберите другой штамп.");
        }
        finally { logger.LogInformation("Selected stamp appearance read ended {Outcome}; {Count} bytes in {ElapsedMs} ms", outcome, bytes, watch.ElapsedMilliseconds); }
    }

    /// <summary>Ограничивает метаданные исходной SQL-функции, не отбрасывая отключённые варианты и не раскрывая закрытые названия в ошибках.</summary>
    private static bool ValidDefinition(DocumentStampDefinition? item) => item is not null && item.Id > 0 &&
        item.Caption is not null && item.Caption.Length <= 50 && item.RequiredSignatures is not null &&
        item.RequiredSignatures.Length <= 1000 && item.ImageBytes is not < 0;
}
