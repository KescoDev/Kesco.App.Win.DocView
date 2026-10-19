using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Связывает просмотр со слоями БД независимо от разрешения физического редактирования и кэшей основы файла.</summary>
/// <remarks>Called only for a requested visible full page/thumbnail. Base pixels are borrowed and unchanged;
/// overlays perform sequential lazy reads and bounded worker composition. Caller owns/cancels the task and
/// rejects late viewport generations. One cumulative deadline includes metadata, signing and native work.</remarks>
public sealed class DocumentStampPageComposer(IDocumentContentReader content, DocumentSignatureService signatures,
    DocumentStampOverlayService overlays, ILogger<DocumentStampPageComposer> logger) : IValidatedSourcePageOverlayComposer, IDocumentImageDisplayOverlayLoader
{
    public Task<IDocumentImageDisplayOverlays> LoadDisplayOverlaysAsync(DocumentReadContext context,DocumentImageMetadata image,CancellationToken token)
        => overlays.LoadDisplayAsync(context,image,token);
    /// <inheritdoc/>
    public Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame baseFrame, CancellationToken token)
        => ComposeCoreAsync(context, expected, pageIndex, viewQuarterTurns, expectedStoredQuarterTurns, baseFrame, token);

    /// <inheritdoc/>
    public Task<PageFrame> ComposeValidatedSourceAsync(DocumentReadContext context, DocumentImagePage source, int pageIndex,
        int viewQuarterTurns, PageFrame baseFrame, CancellationToken token)
        => ComposeCoreAsync(context, source.Image, pageIndex, viewQuarterTurns, source.StoredQuarterTurns, baseFrame, token, source);

    private async Task<PageFrame> ComposeCoreAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex,
        int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame baseFrame, CancellationToken token, DocumentImagePage? reviewedSource = null)
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(baseFrame);
        ArgumentNullException.ThrowIfNull(signatures); // Сохраняем существующий договор конструктора сборки зависимостей.
        if (pageIndex < 0 || viewQuarterTurns is < 0 or > 3 || expectedStoredQuarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = Guid.NewGuid(), ["Operation"] = "Content.Stamps", ["DocumentId"] = expected.DocumentId, ["ImageId"] = expected.ImageId });
        try
        {
            var before = reviewedSource ?? await content.ReadPageAsync(context, expected.DocumentId, expected.ImageId, pageIndex, linked.Token).ConfigureAwait(false);
            if (before is null || before.Image != expected || before.StoredQuarterTurns != expectedStoredQuarterTurns)
                throw new DocumentContentException("Изображение изменилось или больше недоступно. Обновите документ.");
            var composed = await overlays.ComposeCurrentPageAsync(new(context, expected.DocumentId, expected.ImageId),
                checked(pageIndex + 1), before.StoredQuarterTurns, baseFrame, viewQuarterTurns, linked.Token).ConfigureAwait(false);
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
