using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Read-only page overlay port; existing-image access, not permission to place a new stamp, controls reads.</summary>
public interface IDocumentStampOverlayReader
{
    /// <summary>Reads one page's rotation and at most MaximumStamps plus one overflow sentinel, without bitmap payloads.</summary>
    /// <remarks>Null means the exact origin/image is unavailable. Provider owns DB resources; caller owns deadline/task.</remarks>
    Task<DocumentStampPageSource?> ReadPageAsync(DocumentSignatureScope scope, int page, CancellationToken token);
    /// <summary>Reads one existing regular stamp's metadata and at most the configured encoded-byte limit.</summary>
    /// <remarks>Null means unavailable; null bytes with an existing row mean missing/oversized artwork. The caller
    /// owns returned private immutable bytes. Internal mark artwork is a separate client resource, not this query.</remarks>
    Task<DocumentStampOverlaySource?> ReadAppearanceAsync(DocumentSignatureScope scope, int page, int signatureId, CancellationToken token);
}

/// <summary>Lightweight image display read; no signature capability/property/financial snapshot.</summary>
public interface IDocumentImageStampReader
{
    Task<IReadOnlyList<DocumentStampOverlaySource>?> ReadImageDisplayAsync(DocumentSignatureScope scope,CancellationToken token);
    async Task<DocumentImageDisplayOverlays?> ReadImageDisplayStateAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        var stamps = await ReadImageDisplayAsync(scope, token).ConfigureAwait(false);
        return stamps is null ? null : new(stamps, false);
    }
}

/// <summary>Image-level display state, loaded once; annulment is independent of page-specific stamp rows.</summary>
public sealed record DocumentImageDisplayOverlays(IReadOnlyList<DocumentStampOverlaySource> Stamps, bool IsAnnulled);

/// <summary>Provider-owned page metadata transfer; page numbers are one-based, rotation is persisted clockwise degrees.</summary>
public sealed record DocumentStampPageSource(int Page, int Rotation, IReadOnlyList<DocumentStampOverlay> Rows);
/// <summary>One bounded immutable private encoded appearance plus its exact persisted stamp row.</summary>
public sealed record DocumentStampOverlaySource(DocumentStampOverlay Overlay, byte[]? Encoded);
/// <summary>Captured lazy page review; existing stamps render in ascending actual signature identity (DIV-099).</summary>
public sealed record DocumentStampPageReview(DocumentSignatureSnapshot Baseline, int Page, int Rotation,
    ImmutableArray<DocumentStampOverlay> Rows);
/// <summary>Page review availability, without substituting an empty page for denied or obsolete content.</summary>
public sealed record DocumentStampPageResult(DocumentStampReviewOutcome Outcome, DocumentStampPageReview? Review = null);
/// <summary>Actual appearance tied to the refreshed page review; caller owns the encoded memory and eventual decode task.</summary>
public sealed record DocumentStampOverlayAppearance(DocumentStampPageReview Review, DocumentStampOverlay Overlay, ReadOnlyMemory<byte> Encoded);
/// <summary>Appearance availability after authority, signatures, page rotation and row metadata were rechecked.</summary>
public sealed record DocumentStampOverlayAppearanceResult(DocumentStampReviewOutcome Outcome, DocumentStampOverlayAppearance? Appearance = null);

/// <summary>Loads existing DB stamp layers lazily for a visible page, including signed/read-only images.</summary>
/// <remarks>Viewer owns and awaits each call, cancelling it when page/source changes. No WPF context, editing owner,
/// DB mutation, cache or in-process native decode. Each operation has one cumulative 30-second deadline and no automatic retry.
/// Reviews bound stale read races, not a commit transaction; same-length definition changes after reading remain
/// possible. Never use the returned preview as write permission or log its private data/revisions.</remarks>
public sealed partial class DocumentStampOverlayService(IDocumentStampOverlayReader reader, DocumentSignatureService signatures,
    ILogger<DocumentStampOverlayService> logger, IStampPageCompositor compositor, IInternalMarkArtwork artwork)
{
    /// <summary>Maximum metadata rows on a page; shared with the existing bounded B11 signature review.</summary>
    public const int MaximumStamps = 4096;

    /// <summary>Reads only this visible page, retaining actual DB geometry and an independent saved page rotation.</summary>
    public Task<DocumentStampPageResult> ReadPageAsync(DocumentSignatureSnapshot expected, int page, CancellationToken token)
    {
        ValidateTarget(expected, page);
        return Run("Stamp.Page", expected.Scope, ct => ReadPageCoreAsync(expected, page, ct), token);
    }

    /// <summary>Reads one regular stamp after selection/visibility; rejects late results against an independently refreshed page review.</summary>
    public Task<DocumentStampOverlayAppearanceResult> ReadAppearanceAsync(DocumentStampPageReview expected, int signatureId,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected); ValidateTarget(expected.Baseline, expected.Page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(signatureId);
        return Run("Stamp.OverlayAppearance", expected.Baseline.Scope, async ct =>
        {
            ValidateRows(expected.Baseline, expected.Page, expected.Rotation, expected.Rows);
            var chosen = expected.Rows.SingleOrDefault(x => x.Signature.Id == signatureId);
            if (chosen?.Signature.Kind != (byte)DocumentSignatureKind.Stamp)
                return new DocumentStampOverlayAppearanceResult(DocumentStampReviewOutcome.Denied);
            var before = await ReadPageCoreAsync(expected.Baseline, expected.Page, ct).ConfigureAwait(false);
            if (before.Outcome != DocumentStampReviewOutcome.Available) return new(before.Outcome);
            if (!SamePage(expected, before.Review!)) return new(DocumentStampReviewOutcome.Conflict);
            var source = await reader.ReadAppearanceAsync(expected.Baseline.Scope, expected.Page, signatureId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (source is null || source.Overlay != chosen) return new(DocumentStampReviewOutcome.Conflict);
            if (source.Encoded is not { Length: > 0 and <= DocumentStampCatalogService.MaximumAppearanceBytes } encoded ||
                encoded.LongLength != chosen.ImageBytes) throw DocumentStampReadDiagnostic.Invalid("AppearanceRead", "ArtworkUnavailableOrLengthMismatch",
                    signatureId, chosen.ImageBytes, source.Encoded?.LongLength);
            var after = await ReadPageCoreAsync(expected.Baseline, expected.Page, ct).ConfigureAwait(false);
            if (after.Outcome != DocumentStampReviewOutcome.Available) return new(after.Outcome);
            if (!SamePage(expected, after.Review!)) return new(DocumentStampReviewOutcome.Conflict);
            return new(DocumentStampReviewOutcome.Available, new(after.Review!, chosen, encoded));
        }, token);
    }

    /// <summary>Shares the caller's deadline across before/read/after and rejects missing/extra/changed persisted stamp rows.</summary>
    private async Task<DocumentStampPageResult> ReadPageCoreAsync(DocumentSignatureSnapshot expected, int page, CancellationToken token)
    {
        var before = await signatures.ReadAsync(expected.Scope, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (before is null) return new(DocumentStampReviewOutcome.Denied);
        if (!expected.HasSameRevision(before)) return new(DocumentStampReviewOutcome.Conflict);
        var pageResult = await ReadPageFromBaselineAsync(before, page, token).ConfigureAwait(false);
        if (pageResult.Outcome != DocumentStampReviewOutcome.Available) return pageResult;
        var after = await signatures.ReadAsync(expected.Scope, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (after is null) return new(DocumentStampReviewOutcome.Denied);
        if (!expected.HasSameRevision(after)) return new(DocumentStampReviewOutcome.Conflict);
        return new(DocumentStampReviewOutcome.Available, pageResult.Review! with { Baseline = after });
    }

    // Used only inside one admitted composition. This is an operation-local baseline,
    // never a cache or a reusable authority supplied by a view.
    private async Task<DocumentStampPageResult> ReadPageFromBaselineAsync(DocumentSignatureSnapshot baseline, int page, CancellationToken token)
    {
        var source = await reader.ReadPageAsync(baseline.Scope, page, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (source is null) return new(DocumentStampReviewOutcome.Denied);
        if (source.Page != page) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "ReturnedPageMismatch", expected: page, actual: source.Page);
        if (source.Rows is null) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "MissingRows");
        if (source.Rows.Count > MaximumStamps) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "RowBudgetExceeded", expected: MaximumStamps, actual: source.Rows.Count);
        var rows = source.Rows.ToImmutableArray();
        ValidateRows(baseline, page, source.Rotation, rows);
        rows = rows.OrderBy(x => x.Signature.Id).ToImmutableArray();
        return new(DocumentStampReviewOutcome.Available, new(baseline, page, source.Rotation, rows));
    }

    /// <summary>Accepts signed coordinates/angles but not incomplete geometry, duplicate identities or cross-image rows.</summary>
    private static void ValidateRows(DocumentSignatureSnapshot baseline, int page, int rotation, ImmutableArray<DocumentStampOverlay> rows)
    {
        if (rotation is not (0 or 90 or 180 or 270)) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "InvalidPageRotation", actual: rotation);
        if (rows.IsDefault) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "MissingRows");
        if (rows.Length > MaximumStamps) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "RowBudgetExceeded", expected: MaximumStamps, actual: rows.Length);
        foreach (var row in rows)
        {
            if (row?.Signature is not { Id: > 0 } s) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "MissingSignatureIdentity");
            string? reason = s.Page is not > 0 ? "InvalidPage" : s.X is null ? "MissingX" : s.Y is null ? "MissingY" :
                s.Zoom is not > 0 ? "ZoomNotPositive" : s.ImageId != baseline.Scope.ImageId ? "ImageIdentityMismatch" :
                s.Page != page ? "PageIdentityMismatch" : s.Kind is not (100 or 101) ? "UnsupportedSignatureKind" :
                s.Kind == 100 && s.StampId is not > 0 ? "MissingRegularStampIdentity" : row.ImageBytes is < 0 ? "NegativeArtworkLength" : null;
            if (reason is not null) throw DocumentStampReadDiagnostic.Invalid("PageMetadata", reason, s.Id,
                actual: reason == "ZoomNotPositive" ? s.Zoom : reason == "PageIdentityMismatch" ? s.Page : null);
        }
        if (rows.Select(x => x.Signature.Id).Distinct().Count() != rows.Length)
            throw DocumentStampReadDiagnostic.Invalid("PageMetadata", "DuplicateSignatureIdentity");
        var actual = baseline.Properties.Signatures.Where(x => x.ImageId == baseline.Scope.ImageId && x.Page == page && x.Kind is 100 or 101)
            .OrderBy(x => x.Id);
        if (!rows.Select(x => x.Signature).OrderBy(x => x.Id).SequenceEqual(actual))
            throw DocumentStampReadDiagnostic.Invalid("SignatureReview", "PageAndSignatureProjectionMismatch",
                expected: actual.Count(), actual: rows.Length);
    }

    private static bool SamePage(DocumentStampPageReview left, DocumentStampPageReview right) =>
        left.Baseline.HasSameRevision(right.Baseline) && left.Page == right.Page && left.Rotation == right.Rotation && left.Rows.SequenceEqual(right.Rows);

    private static void ValidateTarget(DocumentSignatureSnapshot expected, int page)
    {
        ArgumentNullException.ThrowIfNull(expected); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        if (expected.Scope.ImageId is not > 0) throw new ArgumentException("An actual image is required.", nameof(expected));
    }

    /// <summary>Owns one operation deadline and records safe scope/timing only; private geometry/bytes/captions never enter logs.</summary>
    private async Task<T> Run<T>(string operation, DocumentSignatureScope target, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["DocumentId"] = target.DocumentId, ["ImageId"] = target.ImageId!.Value });
        logger.LogDebug("Existing stamp read started");
        try
        {
            var value = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            outcome = value switch
            {
                DocumentStampPageResult page => page.Outcome.ToString(),
                DocumentStampOverlayAppearanceResult appearance => appearance.Outcome.ToString(),
                DocumentStampComposedPageResult composed => composed.Outcome.ToString(),
                _ => "Completed"
            };
            return value;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Превышено время загрузки штампов страницы."); }
        catch (NotSupportedException error)
        { outcome = "Unsupported"; LogFailure(error); throw DocumentStampReadDiagnostic.Preserve("Наложение штампов для геометрии этой страницы пока не поддерживается.", error, operation); }
        catch (Exception error)
        {
            LogFailure(error);
            throw DocumentStampReadDiagnostic.Preserve("Не удалось загрузить штампы страницы. Обновите документ.", error, operation);
        }
        finally { logger.LogInformation("Existing stamp read ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
        void LogFailure(Exception error)
        {
            var detail = error.Data[DocumentStampReadDiagnostic.DiagnosticKey] as DocumentStampReadDiagnostic;
            logger.LogWarning("Existing stamp read failed with {ExceptionType}: stage {Stage}, reason {Reason}, signature {ItemId}, expected {Expected}, actual {Actual}, inner type {InnerExceptionType}",
                error.GetType().Name, detail?.Stage ?? operation, detail?.Reason ?? "UnclassifiedPrimaryFailure", detail?.SignatureId,
                detail?.Expected, detail?.Actual, error.InnerException?.GetType().Name);
            int depth = 0;
            for (Exception? cause = error; cause is not null && depth < 8; cause = cause.InnerException, depth++)
            {
                // Method identities only: never exception messages, file paths, SQL text or parameter values.
                var frames = new StackTrace(cause, false).GetFrames() ?? [];
                string methods = string.Join(";", frames.Take(12).Select(f => f.GetMethod()).Where(m => m is not null)
                    .Select(m => m!.DeclaringType?.FullName + "." + m.Name));
                logger.LogWarning("Stamp primary chain {Count}: {ExceptionType}, HRESULT {HResult}, methods {TechnicalMethods}",
                    depth, cause.GetType().FullName, cause.HResult, methods);
            }
        }
    }
}
