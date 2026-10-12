using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>B10 viewing bridge to B12 DB layers; independent of physical-edit permission and file-only caches.</summary>
/// <remarks>Called only for a requested visible full page/thumbnail. Base pixels are borrowed and unchanged;
/// overlays perform sequential lazy reads and bounded worker composition. Caller owns/cancels the task and
/// rejects late viewport generations. One cumulative deadline includes metadata, signing and native work.</remarks>
public sealed class DocumentStampPageComposer(IDocumentContentReader content, DocumentSignatureService signatures,
    DocumentStampOverlayService overlays, ILogger<DocumentStampPageComposer> logger) : IDocumentPageOverlayComposer
{
    /// <inheritdoc/>
    public async Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame baseFrame, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(baseFrame);
        if (pageIndex < 0 || viewQuarterTurns is < 0 or > 3 || expectedStoredQuarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "Content.Stamps", ["DocumentId"] = expected.DocumentId, ["ImageId"] = expected.ImageId });
        try
        {
            var before = await content.ReadPageAsync(context, expected.DocumentId, expected.ImageId, pageIndex, linked.Token).ConfigureAwait(false);
            if (before is null || before.Image != expected || before.StoredQuarterTurns != expectedStoredQuarterTurns)
                throw new DocumentContentException("Изображение изменилось или больше недоступно. Обновите документ.");
            var baseline = await signatures.ReadAsync(new(context, expected.DocumentId, expected.ImageId), linked.Token).ConfigureAwait(false);
            if (baseline is null) throw new DocumentContentException("Штампы изображения больше недоступны.");
            var read = await overlays.ReadPageAsync(baseline, checked(pageIndex + 1), linked.Token).ConfigureAwait(false);
            if (read.Outcome != DocumentStampReviewOutcome.Available || read.Review is not { } review ||
                review.Rotation != before.StoredQuarterTurns * 90)
                throw new DocumentContentException("Штампы или поворот страницы изменились. Обновите документ.");
            var composed = await overlays.ComposeAsync(review, baseFrame, viewQuarterTurns, linked.Token).ConfigureAwait(false);
            if (composed.Outcome != DocumentStampReviewOutcome.Available || composed.Frame is not { } frame)
                throw new DocumentContentException("Штампы страницы изменились или больше недоступны. Обновите документ.");
            var after = await content.ReadPageAsync(context, expected.DocumentId, expected.ImageId, pageIndex, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (before != after) throw new DocumentContentException("Изображение изменилось во время загрузки штампов. Обновите документ.");
            outcome = "Completed"; return frame;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Время загрузки штампов страницы истекло."); }
        finally { logger.LogInformation("Visible stamp composition ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
