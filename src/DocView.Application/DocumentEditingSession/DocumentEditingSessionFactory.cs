using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Результат открытия: только Available передаёт вызывающей стороне владение сеансом редактирования.</summary>
/// <remarks>The caller must register/await disposal of a returned owner before exposing commands to any View.</remarks>
public sealed record DocumentEditingOpenResult(DocumentEditingAvailability Availability, DocumentEditingSession? Session = null);

/// <summary>Подготавливает точный архивный источник и создаёт закрытого владельца редактирования после второй проверки полномочий.</summary>
/// <remarks>Presentation/session registry calls this on any context and owns the returned task/owner. Source copying
/// and inspection belong to a technical adapter; pure large graph construction is explicitly offloaded as CPU work.
/// A two-minute non-SQL preparation budget includes copy/inspection; SQL rechecks use the executor's timeout. No overlap for one source is permitted by
/// the composition registry, not by this factory. Cancellation/failure releases its own untransferred lease.
/// Opening never writes to the database/archive or marks a temporary output as saved.</remarks>
public sealed class DocumentEditingSessionFactory(DocumentEditingAccessService authorization, IEditingArtifactProvider provider, IEditingArtifactRenderer renderer,
    IEditingArtifactAnnotationReader annotations, IEditingAnnotationAuthorReader authors,
    ILogger<DocumentEditingSessionFactory> logger, ILogger<DocumentEditingSession> sessionLogger, TimeSpan? operationTimeout = null,
    DocumentFullPageCacheOptions? fullPageCacheOptions = null)
{
    private readonly TimeSpan requestTimeout = Valid(operationTimeout ?? TimeSpan.FromSeconds(30));
    // One shared factory budget prevents each open editor from independently retaining 128 MiB of pages.
    private readonly EditingRenditionCache renditionCache = new(fullPageCacheOptions);
    private static TimeSpan Valid(TimeSpan value) => value > TimeSpan.Zero && value <= TimeSpan.FromMinutes(2)
        ? value : throw new ArgumentOutOfRangeException(nameof(value));

    /// <summary>Открывает чистый черновик точного источника либо отказывает, не оставляя бесхозных подготовленных ресурсов.</summary>
    public async Task<DocumentEditingOpenResult> OpenAsync(DocumentReadContext origin, DocumentImageMetadata expected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(origin); ArgumentNullException.ThrowIfNull(expected);
        token.ThrowIfCancellationRequested(); using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; IEditingArtifactLease? prepared = null;
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Editing.Open",
            ["DocumentId"] = expected.DocumentId,
            ["ImageId"] = expected.ImageId
        });
        logger.LogDebug("Editing source preparation started");
        try
        {
            var initial = await authorization.ReadAsync(origin, expected, linked.Token).ConfigureAwait(false);
            if (initial.Availability != DocumentEditingAvailability.Available)
            { outcome = initial.Availability.ToString(); return new(initial.Availability); }
            var access = initial.Access ?? throw new InvalidDataException("Missing editing baseline.");
            prepared = await provider.OpenSourceAsync(access, linked.Token).ConfigureAwait(false);
            DocumentEditingSession.ValidateArtifact(prepared); linked.Token.ThrowIfCancellationRequested();
            if (prepared.Bytes != expected.Bytes || prepared.NativePages.Length != expected.Pages ||
                prepared.PreferredOutput != (expected.Format == "PDF" ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff))
                throw new InvalidDataException("Prepared source does not match the authorized image.");
            var confirmed = await authorization.RecheckAsync(access, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (confirmed.Availability != DocumentEditingAvailability.Available)
            { outcome = confirmed.Availability.ToString(); return new(confirmed.Availability); }
            var rotations = await authorization.ReadDisplayRotationsAsync(access,linked.Token).ConfigureAwait(false);
            var source = prepared;
            var owner = await Task.Run(() => new DocumentEditingSession(access, source, authorization, provider, renderer, annotations, authors, sessionLogger, requestTimeout, renditionCache),
                linked.Token).ConfigureAwait(false);
            try { owner.InstallDisplayRotations(rotations); }
            catch { prepared = null; await owner.DisposeAsync().ConfigureAwait(false); throw; }
            // Ownership transfers at construction completion. Late cancellation cannot abandon the running owner.
            prepared = null; outcome = "Available"; return new(DocumentEditingAvailability.Available, owner);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Подготовка редактора превысила время ожидания."); }
        catch (DocumentContentException) { outcome = "Unavailable"; throw; }
        catch (Exception error)
        {
            logger.LogWarning("Editing source preparation failed with {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось подготовить рабочую копию изображения для редактирования.");
        }
        finally
        {
            if (prepared is not null)
            {
                try { await prepared.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { logger.LogWarning("Untransferred editing source cleanup failed with {ExceptionType}", error.GetType().Name); }
            }
            logger.LogInformation("Editing source preparation ended {Outcome} in {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds);
        }
    }
}
