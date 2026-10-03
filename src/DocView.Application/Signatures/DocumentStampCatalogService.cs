using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Image-specific stamp definition reads; provider retains the original server permission function.</summary>
public interface IDocumentStampCatalogReader
{
    /// <summary>Returns at most MaximumDefinitions plus one overflow sentinel; no appearance bytes are materialized.</summary>
    /// <remarks>Provider checks actual image/document membership and exact-origin write access. It owns connection/
    /// reader lifetime through DataAccess. Caller owns the cancellable task and finite deadline; no mutation occurs.</remarks>
    Task<IReadOnlyList<DocumentStampDefinition>> ReadDefinitionsAsync(DocumentSignatureScope scope, CancellationToken token);
}

/// <summary>Distinguishes a current choice review from lost access or an obsolete placement context.</summary>
public enum DocumentStampReviewOutcome
{
    /// <summary>Definitions were read between matching current signing reviews; final commit must still recheck.</summary>
    Available,
    /// <summary>The exact origin/image or required write access is no longer available.</summary>
    Denied,
    /// <summary>Content/signatures/authority changed relative to the captured placement context.</summary>
    Conflict
}

/// <summary>Bounded immutable chooser state; disabled definitions retain the original required-approval explanation.</summary>
public sealed record DocumentStampChoiceReview(DocumentSignatureSnapshot Baseline, ImmutableArray<DocumentStampDefinition> Definitions);
/// <summary>A refused read exposes no partial definition list or stale private captions.</summary>
public sealed record DocumentStampReviewResult(DocumentStampReviewOutcome Outcome, DocumentStampChoiceReview? Review = null);

/// <summary>B12 stamp chooser use case, separate from a physical editor and from final B11 signature insertion.</summary>
/// <remarks>Used by the future portable stamp chooser with its captured real-image signing review. Signed images
/// may still allow a stamp; the physical-edit signed-source prohibition is not applied here. Reads preserve
/// original server ACL/approval behavior and recheck B11 content/capability before publication. No image bytes,
/// file/DB writes, substitute-actor override, polling or implicit signing. Caller serializes chooser requests
/// and observes each task; this service runs without a UI context, with a cumulative finite deadline.</remarks>
public sealed class DocumentStampCatalogService(DocumentSignatureService signatures, IDocumentStampCatalogReader reader,
    ILogger<DocumentStampCatalogService> logger, TimeSpan? timeout = null)
{
    /// <summary>Hard chooser metadata bound; an extra provider row signals overflow rather than silently hiding choices.</summary>
    public const int MaximumDefinitions = 4096;
    private readonly TimeSpan deadline = Valid(timeout ?? TimeSpan.FromSeconds(30));
    private static TimeSpan Valid(TimeSpan value) => value > TimeSpan.Zero && value <= TimeSpan.FromMinutes(2)
        ? value : throw new ArgumentOutOfRangeException(nameof(value));

    /// <summary>Reads definitions only for an unchanged current real-image review; denied/conflicting reads publish no data.</summary>
    /// <remarks>No transaction or write is initiated. User cancellation propagates; deadline/provider/data errors
    /// become safe failures without raw SQL, captions, required employee names or opaque revision values.</remarks>
    public async Task<DocumentStampReviewResult> ReadAsync(DocumentSignatureSnapshot expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.Scope.ImageId is not > 0 || expected.Scope.DocumentId <= 0) throw new ArgumentException("A stored image is required.", nameof(expected));
        token.ThrowIfCancellationRequested();
        using var limit = new CancellationTokenSource(deadline);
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
            if (definitions is null || definitions.Count > MaximumDefinitions ||
                definitions.Any(item => item is null || item.Id <= 0 || item.Caption is null || item.Caption.Length > 50 ||
                    item.RequiredSignatures is null || item.RequiredSignatures.Length > 1000 || item.ImageBytes is < 0) ||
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
}
