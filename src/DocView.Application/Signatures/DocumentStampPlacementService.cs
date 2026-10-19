using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Неизменный просмотр выбранного штампа во владении, без временного идентификатора БД и утверждения о сохранении правок.</summary>
/// <remarks>UI owner releases references on selection/source change or close. Encoded bytes must remain exact
/// through eventual confirmation/commit validation. Bitmap pixels are immutable borrowed display data; kind101
/// uses fixed client artwork and has no ordinary definition. Never log this draft or its contents.</remarks>
public sealed record DocumentStampPlacementDraft(DocumentSignatureSnapshot Baseline, DocumentSignatureKind Kind,
    DocumentStampDefinition? Definition, ReadOnlyMemory<byte> Encoded, StampBitmap Bitmap);
/// <summary>Результат подготовки размещения; недоступные и устаревшие результаты не содержат отображаемого черновика.</summary>
public sealed record DocumentStampPlacementResult(DocumentStampReviewOutcome Outcome, DocumentStampPlacementDraft? Draft = null);

/// <summary>Подготавливает просмотры размещения обычного штампа и ДСП между текущими проверками возможностей и изолированным декодированием.</summary>
/// <remarks>Called by the owning chooser/placement ViewModel, which awaits and cancels requests and suppresses
/// stale selection generations. No UI context, stamp write, actor override, undo entry or dirty-save shortcut.
/// Every call owns a cumulative 30-second deadline covering DB reads, worker admission/decode and final review.</remarks>
public sealed class DocumentStampPlacementService(DocumentStampCatalogService catalog, DocumentSignatureService signatures,
    IStampBitmapDecoder decoder, IInternalMarkArtwork artwork, ILogger<DocumentStampPlacementService> logger)
{
    /// <summary>Удерживает фактически выбранное разрешённое определение и его точные закодированные байты; поздние изменения метаданных и полномочий аннулируют просмотр.</summary>
    public Task<DocumentStampPlacementResult> PrepareAsync(DocumentStampChoiceReview expected, int stampId, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stampId);
        return Run("Stamp.PreparePlacement", expected.Baseline.Scope, async ct =>
        {
            var appearance = await catalog.ReadAppearanceAsync(expected, stampId, ct).ConfigureAwait(false);
            if (appearance.Outcome != DocumentStampReviewOutcome.Available) return new(appearance.Outcome);
            var source = appearance.Appearance ?? throw new InvalidDataException("Missing selected stamp appearance.");
            var bitmap = await decoder.DecodeStampAsync(source.Encoded, false, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); ValidateBitmap(bitmap);
            var after = await catalog.ReadAsync(source.Baseline, ct).ConfigureAwait(false);
            if (after.Outcome != DocumentStampReviewOutcome.Available) return new(after.Outcome);
            if (after.Review!.Definitions.SingleOrDefault(x => x.Id == stampId) != source.Definition)
                return new(DocumentStampReviewOutcome.Conflict);
            return new(DocumentStampReviewOutcome.Available,
                new(after.Review.Baseline, DocumentSignatureKind.Stamp, source.Definition, source.Encoded, bitmap));
        }, token);
    }

    /// <summary>Подготавливает постоянную отметку внутреннего использования, только пока фактическое изображение доступно для записи и не имеет подписи вида 101.</summary>
    public Task<DocumentStampPlacementResult> PrepareInternalAsync(DocumentSignatureSnapshot expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return Run("Stamp.PrepareInternal", expected.Scope, async ct =>
        {
            if (!CanAddInternal(expected)) return new(DocumentStampReviewOutcome.Denied);
            var before = await signatures.ReadAsync(expected.Scope, ct).ConfigureAwait(false);
            if (before is null || !CanAddInternal(before)) return new(DocumentStampReviewOutcome.Denied);
            if (!expected.HasSameRevision(before)) return new(DocumentStampReviewOutcome.Conflict);
            var encoded = await artwork.ReadAsync(ct).ConfigureAwait(false);
            if (encoded.Length is < 1 or > StampBitmapProtocol.MaximumEncodedBytes)
                throw new InvalidDataException("Invalid fixed stamp artwork.");
            var bitmap = await decoder.DecodeStampAsync(encoded, true, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); ValidateBitmap(bitmap);
            var after = await signatures.ReadAsync(expected.Scope, ct).ConfigureAwait(false);
            if (after is null || !CanAddInternal(after)) return new(DocumentStampReviewOutcome.Denied);
            if (!expected.HasSameRevision(after)) return new(DocumentStampReviewOutcome.Conflict);
            return new(DocumentStampReviewOutcome.Available, new(after, DocumentSignatureKind.Internal, null, encoded, bitmap));
        }, token);
    }

    private static bool CanAddInternal(DocumentSignatureSnapshot value) => value.CanAdd(DocumentSignatureKind.Internal) &&
        !value.Properties.Signatures.Any(x => x.ImageId == value.Scope.ImageId && x.Kind == (byte)DocumentSignatureKind.Internal);

    /// <summary>Проверяет техническую границу, не предполагая плотность и не выделяя неограниченную память просмотра.</summary>
    private static void ValidateBitmap(StampBitmap bitmap)
    {
        if (bitmap is null || !double.IsFinite(bitmap.DpiX) || !double.IsFinite(bitmap.DpiY) || bitmap.DpiX <= 0 || bitmap.DpiY <= 0 ||
            bitmap.Image is not { Width: > 0 and <= PageProtocol.MaxDimension, Height: > 0 and <= PageProtocol.MaxDimension } image ||
            (long)image.Width * image.Height > PageProtocol.MaxPixels || image.Pixels is null || image.Pixels.LongLength != (long)image.Width * image.Height * 4)
            throw new InvalidDataException("Invalid selected stamp rendition.");
    }

    /// <summary>Записывает только безопасные область, результат и время; без названия определения, пикселей, исходных байтов и закрытого текста исключения.</summary>
    private async Task<DocumentStampPlacementResult> Run(string operation, DocumentSignatureScope target,
        Func<CancellationToken, Task<DocumentStampPlacementResult>> action, CancellationToken token)
    {
        if (target.ImageId is not > 0) throw new ArgumentException("An actual image is required.", nameof(target));
        token.ThrowIfCancellationRequested(); using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["DocumentId"] = target.DocumentId, ["ImageId"] = target.ImageId.Value });
        logger.LogDebug("Stamp placement preparation started");
        try
        {
            var result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            outcome = result.Outcome.ToString(); return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Превышено время подготовки штампа."); }
        catch (Exception error)
        {
            logger.LogWarning("Stamp placement preparation failed with {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось подготовить штамп. Обновите документ и повторите выбор.");
        }
        finally { logger.LogInformation("Stamp placement preparation ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
