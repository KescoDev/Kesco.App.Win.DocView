using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Captured authorized image-edit baseline; possession of this snapshot never grants future write permission.</summary>
public sealed record DocumentEditingAccess(DocumentReadContext Origin, DocumentImageMetadata Image, DocumentPropertySnapshot Properties);

/// <summary>Current edit availability, kept distinct so revocation cannot be mistaken for a source conflict.</summary>
public enum DocumentEditingAvailability
{
    /// <summary>Both the source revision and current write facts permit private physical editing.</summary>
    Available,
    /// <summary>Origin or the required write capability is unavailable; consumers must hide source pixels.</summary>
    Denied,
    /// <summary>Captured image/document facts changed; keep the draft and require explicit reconciliation.</summary>
    Conflict,
    /// <summary>A current image or later form signature forbids physical editing.</summary>
    SignedReadOnly
}

/// <summary>Availability result; only Available includes a fresh exact-origin baseline, never a server save capability.</summary>
public sealed record DocumentEditingAccessCheck(DocumentEditingAvailability Availability, DocumentEditingAccess? Access = null);

/// <summary>B12 current permission/signature/source-revision checks, separate from page state and technical working files.</summary>
/// <remarks>Called by the future owned editing session before source preparation and each accepted destructive
/// operation. B11 property service supplies exact-origin capability/signatures; content reader supplies the whole
/// actual image revision. Source client forbids physical editing with any image signature, including 101; later
/// electronic-form signatures also forbid changing their image. Recheck is not the atomic server save CAS promised
/// only by a separately validated B13 capability. No WPF, paths or streams enter this service.</remarks>
public sealed class DocumentEditingAccessService(DocumentPropertyService properties, IDocumentContentReader content,
    ILogger<DocumentEditingAccessService> logger, TimeSpan? timeout = null)
{
    private readonly TimeSpan deadline = Valid(timeout ?? TimeSpan.FromSeconds(10));
    /// <summary>Reads sparse rotations without repeating the already captured edit authorization.</summary>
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

    /// <summary>Captures an exact current baseline, or denies stale/inaccessible/signed input without preparing any file.</summary>
    /// <remarks>May run on any context; does not capture a Dispatcher. Caller owns the task and token.
    /// A finite dependency deadline returns a safe content error; user cancellation propagates.</remarks>
    public Task<DocumentEditingAccessCheck> ReadAsync(DocumentReadContext origin, DocumentImageMetadata expected, CancellationToken token)
        => ReadCoreAsync(origin, expected, null, token);

    /// <summary>Revalidates both whole document and image revisions before accepting another editing operation.</summary>
    /// <remarks>Unavailable results preserve the existing draft but prohibit new mutations; the presentation owner must
    /// display conflict/revocation and never replace the draft with newly read content automatically.</remarks>
    public Task<DocumentEditingAccessCheck> RecheckAsync(DocumentEditingAccess expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return ReadCoreAsync(expected.Origin, expected.Image, expected.Properties, token);
    }

    /// <summary>Reads a confirmed replacement's actual metadata before applying the normal fresh access policy.</summary>
    internal async Task<DocumentEditingAccessCheck> ReadSavedReplacementAsync(DocumentEditingAccess previous,
        DocumentSaveArtifact artifact, CancellationToken token)
    {
        var catalog = await content.ReadAsync(previous.Origin, previous.Image.DocumentId, token).ConfigureAwait(false);
        var image = catalog?.Images.SingleOrDefault(image => image.DocumentId == previous.Image.DocumentId && image.ImageId == previous.Image.ImageId);
        if (image is null || image.Pages != artifact.Pages || image.Bytes != artifact.Bytes ||
            image.Format != (artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF"))
            return new(DocumentEditingAvailability.Conflict);
        return await ReadAsync(previous.Origin, image, token).ConfigureAwait(false);
    }

    // Nonmutating inspection/render admission only. The session performs the full
    // fresh recheck after the inspection/render before publishing any new result.
    internal Task<DocumentEditingAccessCheck> RecheckForPreviewAsync(DocumentEditingAccess expected, CancellationToken token)
        => ReadCoreAsync(expected.Origin, expected.Image, expected.Properties, token, confirmProperties: false);

    // At publication, read content first and property/permission facts last. Together
    // with preview admission this brackets all native work with two property reads.
    internal Task<DocumentEditingAccessCheck> RecheckPreviewPublicationAsync(DocumentEditingAccess expected, CancellationToken token)
        => ReadCoreAsync(expected.Origin, expected.Image, expected.Properties, token, confirmProperties: false, contentFirst: true);

    /// <summary>Reads independent authorization/content facts and checks their consistent identities before revealing an edit capability.</summary>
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
            // A second independent facts read closes the inspection window for an already completed mutation.
            // B13 still needs its own atomic replacement capability for races after this check returns.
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
