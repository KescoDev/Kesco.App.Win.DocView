using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Owns a private output copy under its real source identity, without archive save or checkpoint authority.</summary>
/// <remarks>The caller retains the source lease until this owner's queue drains. Navigation uses admitted
/// immutable-copy lifetime only; fresh transport rights and full revision checks belong to release adapters.
/// This owner is never registered in the archive editing registry or shared with another editor window.</remarks>
public sealed class OutputEditingOwner : IDocumentEditingDraftOwner, IAsyncDisposable
{
    private readonly DocumentEditingSession session;
    private OutputEditingOwner(DocumentEditingSession session, DocumentEditingAccess? archive)
    { this.session = session; Archive = archive; }
    /// <summary>Exact archive origin and revision when present; never replaced with a local identity.</summary>
    public DocumentEditingAccess? Archive { get; }
    /// <inheritdoc />
    public Guid DraftId => session.DraftId;
    /// <inheritdoc />
    public CancellationToken Lifetime => session.Lifetime;
    /// <inheritdoc />
    public DocumentEditingSubscription Subscribe() => session.Subscribe();
    /// <summary>Creates an independent graph over one caller-owned inspected immutable source.</summary>
    public static async Task<OutputEditingOwner> OpenAsync(IEditingArtifactLease source, DocumentEditingAccess? archive,
        Guid? localSource, Func<bool> isCurrent, IEditingArtifactProvider provider, IEditingArtifactRenderer renderer,
        IEditingArtifactAnnotationReader annotations, IEditingAnnotationAuthorReader authors,
        ILogger<DocumentEditingSession> logger, CancellationToken token, IReadOnlyDictionary<int, int>? initialRotations = null)
    {
        ArgumentNullException.ThrowIfNull(isCurrent);
        if ((archive is not null) == (localSource is not null) || localSource == Guid.Empty)
            throw new ArgumentException("Exactly one original source identity is required.");
        if (!isCurrent()) throw new DocumentContentException("Рабочая копия недоступна.");
        DocumentEditingSession.ValidateArtifact(source);
        var session = await Task.Run(() => new DocumentEditingSession(new Authority(archive, localSource, isCurrent),
            source, provider, renderer, annotations, authors, logger, TimeSpan.FromSeconds(30),
            new EditingRenditionCache(new DocumentFullPageCacheOptions(false)), ownsInitialSource: false, initialPageRotations: initialRotations), token).ConfigureAwait(false);
        session.InstallDisplayRotations(new Dictionary<int, int>());
        return new(session, archive);
    }
    /// <inheritdoc />
    public Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token)
    {
        // Explicit allowlist: callers cannot acquire archive save/stamp/download authority
        // by retaining the real baseline or by invoking a hidden command directly.
        return request is CaptureEditingOutputCopy && Archive is null ||
            request is ReadEditingState or RevalidateEditing or RenderEditingPage or PrepareEditingThumbnails or
            ReadEditingAnnotations or ReadEditingAnnotationGroups or RotateEditingPages or ColorEditingPages or
            ChangeEditingOutput or ApplyEditingOutputOptions or ChangeEditingAnnotationOutput or ChangeEditingStampOutput or ShiftEditingPage or
            AddEditingAnnotation or EditEditingAnnotation or MoveEditingAnnotation or RemoveEditingAnnotations or UndoEditing or RedoEditing
            ? session.ExecuteAsync(request, token)
            : Task.FromResult(new EditingRequestResult(EditingRequestOutcome.Unavailable, Error: "Действие недоступно в копии для отправки."));
    }
    /// <inheritdoc />
    public ValueTask DisposeAsync() => session.DisposeAsync();
    private sealed class Authority(DocumentEditingAccess? archive, Guid? local, Func<bool> current) : IDocumentEditingSourceAuthority
    {
        public DocumentEditingAccess? ArchiveAccess => archive;
        public AcquiredFaxDocumentSaveSource? Acquisition => null;
        public Guid? LocalSourceId => local;
        public Task<DocumentEditingAvailability> RecheckAsync(CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(current() ? DocumentEditingAvailability.Available : DocumentEditingAvailability.Conflict); }
        public Task<IReadOnlyDictionary<int, int>> ReadThumbnailRotationsAsync(IReadOnlyList<int> pages, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>()); }
    }
}
