using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

public sealed partial class DocumentStampCommitService
{
    /// <inheritdoc/>
    public async Task<DocumentStampCommitResult> RestoreAsync(DocumentSignatureSnapshot expected,
        DocumentPropertySignature removed, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); ArgumentNullException.ThrowIfNull(removed);
        if (expected.Scope.ImageId is not > 0 || removed.ImageId != expected.Scope.ImageId || removed.Id <= 0 ||
            removed.Kind is not (100 or 101) || removed.ActorId != expected.Properties.ActorId ||
            removed.EmployeeForId != expected.Properties.ActorId || removed.Page is not > 0 || removed.X is null ||
            removed.Y is null || removed.Zoom is not > 0 || expected.Properties.Signatures.IsDefault ||
            (removed.Kind == 100 ? removed.StampId is not > 0 : removed.StampId is not null))
            return new(DocumentStampCommitOutcome.Denied);
        if (expected.Properties.Signatures.Any(x => x.Id == removed.Id)) return new(DocumentStampCommitOutcome.Conflict);
        using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); var outcome = DocumentStampCommitOutcome.Failed;
        try
        {
            ReadOnlyMemory<byte> encoded = default; string? caption = null;
            if (removed.Kind == 100)
            {
                var choices = await catalog.ReadAsync(expected, linked.Token).ConfigureAwait(false);
                if (choices.Outcome != DocumentStampReviewOutcome.Available) return Finish(Map(choices.Outcome));
                var choice = choices.Review!.Definitions.SingleOrDefault(x => x.Id == removed.StampId);
                if (choice?.CanPlace != true) return Finish(DocumentStampCommitOutcome.Denied);
                var appearance = await catalog.ReadAppearanceAsync(choices.Review, choice.Id, linked.Token).ConfigureAwait(false);
                if (appearance.Outcome != DocumentStampReviewOutcome.Available) return Finish(Map(appearance.Outcome));
                encoded = appearance.Appearance!.Encoded; caption = appearance.Appearance.Definition.Caption;
            }
            var page = await overlays.ReadPageAsync(expected, removed.Page.Value, linked.Token).ConfigureAwait(false);
            if (page.Outcome != DocumentStampReviewOutcome.Available) return Finish(Map(page.Outcome));
            var geometry = new DocumentSignatureGeometry(removed.StampId, removed.Page.Value, removed.X.Value,
                removed.Y.Value, removed.Zoom.Value, removed.Rotation ?? 0);
            var intent = new DocumentSignatureIntent((DocumentSignatureKind)removed.Kind, expected.Properties.ActorId, false, false, geometry);
            var guard = new DocumentStampWriteGuard(page.Review!.Rotation, encoded, caption, RestoreHistoricalGeometry: true);
            var result = await RunAsync(new(expected, page.Review, intent, guard), linked.Token).ConfigureAwait(false);
            outcome = result.Outcome; return result;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        { return Finish(token.IsCancellationRequested ? DocumentStampCommitOutcome.Cancelled : DocumentStampCommitOutcome.Failed); }
        catch (Exception error)
        {
            // Все фактические записи наблюдает и классифицирует RunAsync; сюда поступают только ошибки чтения и подготовки.
            try { logger.LogWarning("Stamp history preparation failed with {ExceptionType}", error.GetType().Name); } catch { }
            return Finish(DocumentStampCommitOutcome.Failed);
        }
        finally
        {
            try
            {
                logger.LogInformation("Stamp history restoration ended {Outcome} for document {DocumentId} image {ImageId} in {ElapsedMs} ms",
                outcome, expected.Scope.DocumentId, expected.Scope.ImageId, watch.ElapsedMilliseconds);
            }
            catch { }
        }
        DocumentStampCommitResult Finish(DocumentStampCommitOutcome value) { outcome = value; return new(value); }
    }

    private static DocumentStampCommitOutcome Map(DocumentStampReviewOutcome outcome) =>
        outcome == DocumentStampReviewOutcome.Denied ? DocumentStampCommitOutcome.Denied : DocumentStampCommitOutcome.Conflict;
}
