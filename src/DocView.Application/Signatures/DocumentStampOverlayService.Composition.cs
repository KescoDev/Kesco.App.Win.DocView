using System.Runtime.CompilerServices;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Постоянное оформление для внутреннего использования в виде ограниченных байтов; без прежнего менеджера ресурсов и зависимости от интерфейса.</summary>
public interface IInternalMarkArtwork
{
    /// <summary>Возвращает принадлежащие вызывающей стороне неизменные закодированные байты с исходной физической плотностью.</summary>
    /// <remarks>Caller owns the cancellable task and bytes; no decoder runs here and no global/full-page cache is required.</remarks>
    Task<ReadOnlyMemory<byte>> ReadAsync(CancellationToken token);
}
/// <summary>Завершённая проверка наложений страницы и неизменный кадр либо явная недоступность или устаревание без пикселей.</summary>
/// <remarks>A no-layer result may borrow the original immutable pixel array. File-only cache evidence is removed
/// in every case. The owning viewer still rejects late selection generations before publishing the frame.</remarks>
public sealed record DocumentStampComposedPageResult(DocumentStampReviewOutcome Outcome, DocumentStampPageReview? Review = null,
    PageFrame? Frame = null);

public sealed partial class DocumentStampOverlayService
{
    /// <summary>Читает и собирает текущую страницу в одной управляемой операции без повторных проверок допуска.</summary>
    /// <remarks>A fresh initial signature/page read and complete final review bracket all artwork/native work.
    /// No baseline survives this request; standalone reviewed composition retains its original checks.</remarks>
    public Task<DocumentStampComposedPageResult> ComposeCurrentPageAsync(DocumentSignatureScope scope, int page,
        int expectedStoredQuarterTurns, PageFrame baseFrame, int viewQuarterTurns, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(scope); ArgumentNullException.ThrowIfNull(baseFrame);
        if (page < 1 || expectedStoredQuarterTurns is < 0 or > 3 || viewQuarterTurns is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(page));
        return Run("Stamp.ComposePage", scope, async ct =>
        {
            var baseline = await signatures.ReadAsync(scope, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (baseline is null) return new DocumentStampComposedPageResult(DocumentStampReviewOutcome.Denied);
            ValidateTarget(baseline, page);
            var read = await ReadPageFromBaselineAsync(baseline, page, ct).ConfigureAwait(false);
            if (read.Outcome != DocumentStampReviewOutcome.Available) return new(read.Outcome);
            if (read.Review!.Rotation != expectedStoredQuarterTurns * 90) return new(DocumentStampReviewOutcome.Conflict);
            return await ComposeCoreAsync(read.Review, baseFrame, viewQuarterTurns, ct, alreadyReviewed: true).ConfigureAwait(false);
        }, token);
    }

    /// <summary>Собирает существующие штампы БД текущей страницы между полными свежими проверками, последовательно читая закодированное оформление.</summary>
    /// <remarks>Caller must obtain baseFrame from the authorized renderer for expected.Baseline's exact image;
    /// it stays immutable through completion. Same-render metadata proves page index/applied rotation/source
    /// units, not database authority. The page/view owner supplies its current extra quarter-turns. No editing
    /// session or write is created. One cumulative deadline includes queue, lazy DB reads, decode and final review.</remarks>
    public Task<DocumentStampComposedPageResult> ComposeAsync(DocumentStampPageReview expected, PageFrame baseFrame,
        int viewQuarterTurns, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(baseFrame);
        ValidateTarget(expected.Baseline, expected.Page);
        if (viewQuarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(viewQuarterTurns));
        return Run("Stamp.ComposePage", expected.Baseline.Scope,
            ct => ComposeCoreAsync(expected, baseFrame, viewQuarterTurns, ct), token);
    }

    private async Task<DocumentStampComposedPageResult> ComposeCoreAsync(DocumentStampPageReview expected, PageFrame baseFrame,
        int viewQuarterTurns, CancellationToken ct, bool alreadyReviewed = false)
        {
            ValidateRows(expected.Baseline, expected.Page, expected.Rotation, expected.Rows);
            if (!alreadyReviewed)
            {
                var before = await ReadPageCoreAsync(expected.Baseline, expected.Page, ct).ConfigureAwait(false);
                if (before.Outcome != DocumentStampReviewOutcome.Available) return new(before.Outcome);
                if (!SamePage(expected, before.Review!)) return new(DocumentStampReviewOutcome.Conflict);
            }
            if (baseFrame.PageCount < expected.Page || baseFrame.Width is < 1 or > PageProtocol.MaxDimension ||
                baseFrame.Height is < 1 or > PageProtocol.MaxDimension || (long)baseFrame.Width * baseFrame.Height > PageProtocol.MaxPixels ||
                baseFrame.Pixels is null || baseFrame.Pixels.LongLength != (long)baseFrame.Width * baseFrame.Height * 4)
                throw DocumentStampReadDiagnostic.Invalid("StampBaseFrame", "InvalidDimensionsOrPixelLength", expected: (long)baseFrame.Width * baseFrame.Height * 4, actual: baseFrame.Pixels?.LongLength);
            PageFrame result;
            if (expected.Rows.IsEmpty) result = baseFrame with { SourceEvidence = null };
            else
            {
                var view = baseFrame.StampView ?? throw new NotSupportedException("Unknown stamp source coordinates.");
                view.Validate();
                if (view.PageIndex != expected.Page - 1 || view.QuarterTurns != (expected.Rotation / 90 + viewQuarterTurns) % 4)
                    return new(DocumentStampReviewOutcome.Conflict);
                result = await compositor.ComposeStampsAsync(baseFrame, view.Page, view.PageToFrame, expected.Rows.Length,
                    ReadLayersAsync(expected, ct), ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (result.PageCount != baseFrame.PageCount)
                    throw DocumentStampReadDiagnostic.Invalid("StampResult", "PageCountChanged", expected: baseFrame.PageCount, actual: result.PageCount);
                if (result.Width != baseFrame.Width || result.Height != baseFrame.Height)
                    throw DocumentStampReadDiagnostic.Invalid("StampResult", "DimensionsChanged");
                if (result.Pixels is null || result.Pixels.Length != baseFrame.Pixels.Length)
                    throw DocumentStampReadDiagnostic.Invalid("StampResult", "PixelLengthChanged", expected: baseFrame.Pixels.Length, actual: result.Pixels?.Length);
                if (result.StampView != baseFrame.StampView)
                    throw DocumentStampReadDiagnostic.Invalid("StampResult", "SourceCoordinatesChanged");
                if (result.SourceEvidence is not null)
                    throw DocumentStampReadDiagnostic.Invalid("StampResult", "BaseFileEvidenceRetainedAfterComposition");
            }
            var after = alreadyReviewed
                ? await ReadPageFromBaselineAsync(expected.Baseline, expected.Page, ct).ConfigureAwait(false)
                : await ReadPageCoreAsync(expected.Baseline, expected.Page, ct).ConfigureAwait(false);
            if (after.Outcome != DocumentStampReviewOutcome.Available) return new(after.Outcome);
            if (!SamePage(expected, after.Review!)) return new(DocumentStampReviewOutcome.Conflict);
            if (alreadyReviewed)
            {
                var confirmed = await signatures.ReadAsync(expected.Baseline.Scope, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (confirmed is null) return new(DocumentStampReviewOutcome.Denied);
                if (!expected.Baseline.HasSameRevision(confirmed)) return new(DocumentStampReviewOutcome.Conflict);
                after = after with { Review = after.Review! with { Baseline = confirmed } };
            }
            return new(DocumentStampReviewOutcome.Available, after.Review, result with {
                IsAnnulled = after.Review!.Baseline.Properties.Signatures.Any(signature =>
                    signature.ImageId == after.Review.Baseline.Scope.ImageId && signature.Kind == (byte)DocumentSignatureKind.Annul)
            });
        }

    /// <summary>Читает один источник при каждом продвижении потребителя; полные проверки страницы обрамляют поток, а не повторяются для каждого слоя.</summary>
    /// <remarks>Existing-stamp SQL still checks exact-origin access on each read. Renderer cancellation is combined
    /// with the workflow deadline by the async iterator. The yielded bytes remain immutable through advancement.</remarks>
    private async IAsyncEnumerable<EncodedStampLayer> ReadLayersAsync(DocumentStampPageReview expected,
        [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var row in expected.Rows)
        {
            token.ThrowIfCancellationRequested(); var signature = row.Signature;
            bool internalMark = signature.Kind == (byte)DocumentSignatureKind.Internal;
            ReadOnlyMemory<byte> encoded;
            if (internalMark) encoded = await artwork.ReadAsync(token).ConfigureAwait(false);
            else
            {
                var source = await reader.ReadAppearanceAsync(expected.Baseline.Scope, expected.Page, signature.Id, token).ConfigureAwait(false);
                if (source is null) throw DocumentStampReadDiagnostic.Invalid("StampArtwork", "AppearanceDisappeared", signature.Id);
                if (source.Overlay != row) throw DocumentStampReadDiagnostic.Invalid("StampArtwork", "ProjectionChanged", signature.Id);
                if (source.Encoded is null || source.Encoded.LongLength != row.ImageBytes)
                    throw DocumentStampReadDiagnostic.Invalid("StampArtwork", "AppearanceLengthChanged", signature.Id, row.ImageBytes, source.Encoded?.LongLength);
                encoded = source.Encoded;
            }
            token.ThrowIfCancellationRequested();
            if (encoded.Length is < 1 or > DocumentStampCatalogService.MaximumAppearanceBytes)
                throw DocumentStampReadDiagnostic.Invalid("StampArtwork", "AppearanceOutsideByteBudget", signature.Id,
                    DocumentStampCatalogService.MaximumAppearanceBytes, encoded.Length);
            yield return new(new(signature.X!.Value, signature.Y!.Value, expected.Rotation, signature.Rotation ?? 0), internalMark, encoded);
        }
    }
}
