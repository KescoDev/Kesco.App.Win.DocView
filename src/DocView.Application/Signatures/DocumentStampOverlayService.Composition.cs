using System.Runtime.CompilerServices;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Fixed internal-use artwork supplied as plain bounded bytes; no legacy resource manager or GUI dependency.</summary>
public interface IInternalMarkArtwork
{
    /// <summary>Returns caller-owned immutable encoded bytes retaining the original physical density.</summary>
    /// <remarks>Caller owns the cancellable task and bytes; no decoder runs here and no global/full-page cache is required.</remarks>
    Task<ReadOnlyMemory<byte>> ReadAsync(CancellationToken token);
}
/// <summary>Completed page overlay review and immutable frame, or an explicit unavailable/obsolete result with no pixels.</summary>
/// <remarks>A no-layer result may borrow the original immutable pixel array. File-only cache evidence is removed
/// in every case. The owning viewer still rejects late selection generations before publishing the frame.</remarks>
public sealed record DocumentStampComposedPageResult(DocumentStampReviewOutcome Outcome, DocumentStampPageReview? Review = null,
    PageFrame? Frame = null);

public sealed partial class DocumentStampOverlayService
{
    /// <summary>Composes the current page's existing DB stamps between complete fresh reviews, reading encoded artwork sequentially.</summary>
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
        return Run("Stamp.ComposePage", expected.Baseline.Scope, async ct =>
        {
            ValidateRows(expected.Baseline, expected.Page, expected.Rotation, expected.Rows);
            var before = await ReadPageCoreAsync(expected.Baseline, expected.Page, ct).ConfigureAwait(false);
            if (before.Outcome != DocumentStampReviewOutcome.Available) return new DocumentStampComposedPageResult(before.Outcome);
            if (!SamePage(expected, before.Review!)) return new(DocumentStampReviewOutcome.Conflict);
            if (baseFrame.PageCount < expected.Page || baseFrame.Width is < 1 or > PageProtocol.MaxDimension ||
                baseFrame.Height is < 1 or > PageProtocol.MaxDimension || (long)baseFrame.Width * baseFrame.Height > PageProtocol.MaxPixels ||
                baseFrame.Pixels is null || baseFrame.Pixels.LongLength != (long)baseFrame.Width * baseFrame.Height * 4)
                throw new InvalidDataException("Invalid stamp base page.");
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
                if (result.PageCount != baseFrame.PageCount || result.Width != baseFrame.Width || result.Height != baseFrame.Height ||
                    result.Pixels is null || result.Pixels.Length != baseFrame.Pixels.Length || result.StampView != baseFrame.StampView ||
                    result.SourceEvidence is not null) throw new InvalidDataException("Invalid composed stamp page.");
            }
            var after = await ReadPageCoreAsync(expected.Baseline, expected.Page, ct).ConfigureAwait(false);
            if (after.Outcome != DocumentStampReviewOutcome.Available) return new(after.Outcome);
            if (!SamePage(expected, after.Review!)) return new(DocumentStampReviewOutcome.Conflict);
            return new(DocumentStampReviewOutcome.Available, after.Review, result);
        }, token);
    }

    /// <summary>Reads one source per consumer advance; full page reviews bracket this stream rather than repeat for every layer.</summary>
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
                if (source is null || source.Overlay != row || source.Encoded is null || source.Encoded.LongLength != row.ImageBytes)
                    throw new InvalidDataException("Stamp appearance changed during composition.");
                encoded = source.Encoded;
            }
            token.ThrowIfCancellationRequested();
            if (encoded.Length is < 1 or > DocumentStampCatalogService.MaximumAppearanceBytes)
                throw new InvalidDataException("Unavailable bounded stamp artwork.");
            yield return new(new(signature.X!.Value, signature.Y!.Value, expected.Rotation, signature.Rotation ?? 0), internalMark, encoded);
        }
    }
}
