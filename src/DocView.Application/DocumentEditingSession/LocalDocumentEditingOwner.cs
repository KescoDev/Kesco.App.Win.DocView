using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Владеет закрытым редактором явно выбранного локального файла; не выдумывает архивную или факсовую идентичность.</summary>
public sealed class LocalDocumentEditingOwner : IDocumentEditingDraftOwner, IAsyncDisposable
{
    private readonly DocumentEditingSession session;
    private LocalDocumentEditingOwner(DocumentEditingSession session) => this.session = session;
    /// <inheritdoc />
    public Guid DraftId => session.DraftId;
    /// <inheritdoc />
    public CancellationToken Lifetime => session.Lifetime;
    /// <inheritdoc />
    public Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token) => session.ExecuteAsync(request, token);
    /// <summary>Подписывает одно принадлежащее владельцу представление редактора на обычный поток публикаций.</summary>
    public DocumentEditingSubscription Subscribe() => session.Subscribe();
    /// <summary>Передаёт только уже проверенный рабочий источник вызывающей стороны после успешной проверки текущих локальных полномочий.</summary>
    public static async Task<LocalDocumentEditingOwner> OpenAsync(Guid sourceId, IEditingArtifactLease prepared,
        Func<CancellationToken, Task<DocumentEditingAvailability>> recheck, IEditingArtifactProvider provider,
        IEditingArtifactRenderer renderer, IEditingArtifactAnnotationReader annotations, IEditingAnnotationAuthorReader authors,
        ILogger<DocumentEditingSession> logger, CancellationToken token)
    {
        if (sourceId == Guid.Empty) throw new ArgumentException("Local source identity required.");
        ArgumentNullException.ThrowIfNull(recheck);
        if (await recheck(token).ConfigureAwait(false) != DocumentEditingAvailability.Available)
            throw new DocumentContentException("Исходный файл изменился или недоступен.");
        DocumentEditingSession.ValidateArtifact(prepared);
        return await Task.Run(() => new LocalDocumentEditingOwner(new DocumentEditingSession(new LocalAuthority(sourceId, recheck),
            prepared, provider, renderer, annotations, authors, logger, TimeSpan.FromSeconds(30),
            new EditingRenditionCache(new DocumentFullPageCacheOptions(Enabled: false)))), token).ConfigureAwait(false);
    }
    /// <summary>Условное закрытие использует обычную очередь и сохраняет более позднюю версию или черновик с правками без принятого решения.</summary>
    public async Task<bool> CloseAsync(long revision, bool discard, CancellationToken token)
    {
        var result = await session.ExecuteAsync(new CloseEditingOwner(revision, discard), token).ConfigureAwait(false);
        if (result.Outcome != EditingRequestOutcome.Closed) return false;
        await session.DisposeAsync().ConfigureAwait(false); return true;
    }
    /// <inheritdoc />
    public ValueTask DisposeAsync() => session.DisposeAsync();
    private sealed class LocalAuthority(Guid id, Func<CancellationToken, Task<DocumentEditingAvailability>> recheck) : IDocumentEditingSourceAuthority
    {
        public Guid? LocalSourceId => id;
        public DocumentEditingAccess? ArchiveAccess => null;
        public AcquiredFaxDocumentSaveSource? Acquisition => null;
        public async Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token)
        {
            var result = await recheck(token).ConfigureAwait(false);
            return Enum.IsDefined(result) ? result : throw new InvalidDataException("Invalid local source availability.");
        }
    }
}
