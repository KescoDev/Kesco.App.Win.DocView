using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Создаёт существующий закрытый редактор по реальному источнику неархивированного факса, без подставных архивных метаданных.</summary>
/// <remarks>Caller/registered owner must await and own any returned session. Two-minute preparation deadline;
/// authority → fresh source lease → exact inspection → authority → transfer. Graph construction is CPU work
/// offloaded from UI. No SQL/write, source deletion, private-copy replay, dirty checkpoint or save is performed.
/// Composition prevents overlapping drafts for one source; this factory alone does not enforce shared ownership.</remarks>
public sealed class DocumentAcquisitionEditingSessionFactory
{
    private readonly IFaxAcquisitionEditingAuthorityReader authority;
    private readonly IDocumentSaveFaxSourceReader sources;
    private readonly IEditingArtifactProvider provider;
    private readonly IEditingArtifactRenderer renderer;
    private readonly IEditingArtifactAnnotationReader annotations;
    private readonly IEditingAnnotationAuthorReader authors;
    private readonly ILogger<DocumentAcquisitionEditingSessionFactory> logger;
    private readonly ILogger<DocumentEditingSession> sessionLogger;
    private readonly EditingRenditionCache renditionCache = new(new DocumentFullPageCacheOptions(Enabled: false));

    /// <summary>Заимствует точные полномочия получения и существующие интерфейсы редактирования через рабочий процесс; создание объекта не выполняет ввод-вывод.</summary>
    public DocumentAcquisitionEditingSessionFactory(IFaxAcquisitionEditingAuthorityReader authority, IDocumentSaveFaxSourceReader sources,
        IEditingArtifactProvider provider, IEditingArtifactRenderer renderer, IEditingArtifactAnnotationReader annotations,
        IEditingAnnotationAuthorReader authors, ILogger<DocumentAcquisitionEditingSessionFactory> logger, ILogger<DocumentEditingSession> sessionLogger)
    {
        this.authority = authority ?? throw new ArgumentNullException(nameof(authority));
        this.sources = sources ?? throw new ArgumentNullException(nameof(sources));
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        this.annotations = annotations ?? throw new ArgumentNullException(nameof(annotations));
        this.authors = authors ?? throw new ArgumentNullException(nameof(authors));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.sessionLogger = sessionLogger ?? throw new ArgumentNullException(nameof(sessionLogger));
    }

    /// <summary>Передаёт чистый сеанс точного источника только после независимой проверки рабочей копии и повторной проверки текущих полномочий.</summary>
    /// <remarks>Cancellation/error before transfer disposes only the newly owned working lease. Once constructed,
    /// the caller owns the session even if cancellation arrives later. Full-page caching remains disabled.</remarks>
    public async Task<DocumentEditingOpenResult> OpenAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate(); token.ThrowIfCancellationRequested();
        IEditingArtifactLease? prepared = null;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        try
        {
            var captured = new FaxEditingSourceAuthority(source, authority);
            var initial = await captured.RecheckAsync(linked.Token).ConfigureAwait(false);
            if (initial != DocumentEditingAvailability.Available) { outcome = initial.ToString(); return new(initial); }
            prepared = await sources.OpenAsync(source, linked.Token).ConfigureAwait(false);
            DocumentEditingSession.ValidateArtifact(prepared);
            if (prepared.Bytes != source.Artifact.Bytes || prepared.NativePages.Length != source.Artifact.Pages ||
                prepared.PreferredOutput != source.Artifact.Format || !string.Equals(prepared.Sha256, source.Artifact.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Acquisition working lease differs from original source.");
            var confirmed = await captured.RecheckAsync(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            if (confirmed != DocumentEditingAvailability.Available) { outcome = confirmed.ToString(); return new(confirmed); }
            var lease = prepared;
            var session = await Task.Run(() => new DocumentEditingSession(captured, lease, provider, renderer, annotations, authors,
                sessionLogger, TimeSpan.FromSeconds(30), renditionCache), linked.Token).ConfigureAwait(false);
            prepared = null; outcome = "Available"; return new(DocumentEditingAvailability.Available, session);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (DocumentSaveOperationException failure) { outcome = failure.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { logger.LogWarning("Acquisition editor preparation failed: {SourceId}; {ExceptionType}", source.SourceId, error.GetType().Name); } catch { }
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            if (prepared is not null)
                try { await prepared.DisposeAsync().ConfigureAwait(false); }
                catch { try { logger.LogWarning("Acquisition editor untransferred lease cleanup incomplete: {SourceId}", source.SourceId); } catch { } }
            try
            {
                logger.LogInformation("Acquisition editor preparation: {SourceId}; {Outcome}; {ElapsedMs} ms",
                source.SourceId, outcome, watch.ElapsedMilliseconds);
            }
            catch { }
        }
    }
}
