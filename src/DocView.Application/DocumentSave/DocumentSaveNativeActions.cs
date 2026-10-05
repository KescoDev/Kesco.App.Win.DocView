using DocView.Domain;

namespace DocView.Application;

/// <summary>Owned desktop handoffs after B13's verified native completion and current actor/document checks.</summary>
/// <remarks>Platform composition supplies actual finite window/navigation/form workflows. Handoffs cannot
/// save the file again, mutate an unrelated draft, or treat an opened form as a persisted server result.
/// Message completion distinguishes confirmed dispatch, explicit user cancel and uncertain/failed dispatch.</remarks>
public interface IDocumentSaveDesktopActions
{
    /// <summary>Registers a saved-document window; completion means ownership transfer, not eventual user close.</summary>
    Task<DocumentSaveIssue> OpenWindowAsync(DocumentSaveIdentities identities, CancellationToken token);
    /// <summary>Owns and drains the existing message composer, including cancellation and mailing-list children.</summary>
    Task<DocumentSaveMessageResult> ComposeMessageAsync(int actorId, DocumentSaveIdentities identities, bool forced, CancellationToken token);
    /// <summary>Queues invalidation and optional navigation using the captured saved identities and current context.</summary>
    Task<DocumentSaveIssue> RefreshAndNavigateAsync(DocumentSaveIdentities identities, bool navigate, CancellationToken token);
    /// <summary>Transfers ordinary/slave form ownership to the existing form workflow, without claiming persistence.</summary>
    Task<DocumentSaveIssue> OpenFormAsync(DocumentSaveIdentities identities, bool slave, CancellationToken token);
}

/// <summary>Native B13 optional actions backed by existing Work/property use cases and owned desktop handoffs.</summary>
/// <remarks>Used only by DocumentSaveFollowUps after complete native provenance validation; the stand runtime
/// must never compose this adapter. Binds the authenticated actor, rechecks exact DocumentNodeContext before
/// each handoff and adds Work at that actor's root. Existing services own provider rights and original writes;
/// no new writer, client save transaction, retry or acquisition cleanup. Caller owns tasks/deadlines and
/// cancellation; no UI context is captured. Optional failures do not revoke the already completed save.</remarks>
public sealed class DocumentSaveNativeActions : IDocumentSavePostSaveActions
{
    private readonly int actorId;
    private readonly DocumentWorkService work;
    private readonly DocumentPropertyService properties;
    private readonly IDocumentSaveDesktopActions desktop;

    /// <summary>Binds native use cases to one authenticated actor; constructing it performs no provider operation.</summary>
    public DocumentSaveNativeActions(int actorId, DocumentWorkService work, DocumentPropertyService properties,
        IDocumentSaveDesktopActions desktop)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        this.actorId = actorId; this.work = work ?? throw new ArgumentNullException(nameof(work));
        this.properties = properties ?? throw new ArgumentNullException(nameof(properties));
        this.desktop = desktop ?? throw new ArgumentNullException(nameof(desktop));
    }

    /// <inheritdoc />
    public async Task<DocumentSaveIssue> AddToWorkAsync(int actorId, DocumentSaveIdentities identities, CancellationToken token)
    {
        if (actorId != this.actorId || !await IsCurrentAsync(identities, token).ConfigureAwait(false)) return DocumentSaveIssue.Denied;
        var current = await work.ReadAsync(identities.DocumentId, actorId, token).ConfigureAwait(false);
        if (current is null) return DocumentSaveIssue.Denied;
        token.ThrowIfCancellationRequested();
        var receipt = await work.AddAsync(identities.DocumentId, new(actorId, null), token).ConfigureAwait(false);
        // A normal verified write receipt survives late caller cancellation; there is no automatic retry.
        return receipt is null ? DocumentSaveIssue.Denied : DocumentSaveIssue.None;
    }

    /// <inheritdoc />
    public async Task<DocumentSaveIssue> OpenWindowAsync(DocumentSaveIdentities identities, CancellationToken token) =>
        await IsCurrentAsync(identities, token).ConfigureAwait(false)
            ? await desktop.OpenWindowAsync(identities, token).ConfigureAwait(false) : DocumentSaveIssue.Denied;

    /// <inheritdoc />
    public async Task<DocumentSaveMessageResult> ComposeMessageAsync(int actorId, DocumentSaveIdentities identities, bool forced, CancellationToken token) =>
        actorId == this.actorId && await IsCurrentAsync(identities, token).ConfigureAwait(false)
            ? await desktop.ComposeMessageAsync(actorId, identities, forced, token).ConfigureAwait(false)
            : new(DocumentSaveMessageOutcome.Failed, DocumentSaveIssue.Denied);

    /// <inheritdoc />
    public async Task<DocumentSaveIssue> RefreshAndNavigateAsync(DocumentSaveIdentities identities, bool navigate, CancellationToken token) =>
        await IsCurrentAsync(identities, token).ConfigureAwait(false)
            ? await desktop.RefreshAndNavigateAsync(identities, navigate, token).ConfigureAwait(false) : DocumentSaveIssue.Denied;

    /// <inheritdoc />
    public async Task<DocumentSaveIssue> OpenFormAsync(DocumentSaveIdentities identities, bool slave, CancellationToken token) =>
        await IsCurrentAsync(identities, token).ConfigureAwait(false)
            ? await desktop.OpenFormAsync(identities, slave, token).ConfigureAwait(false) : DocumentSaveIssue.Denied;

    /// <summary>Rechecks the native exact document and authenticated actor; numeric IDs are not authority on their own.</summary>
    private async Task<bool> IsCurrentAsync(DocumentSaveIdentities identities, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(identities); identities.Validate(); token.ThrowIfCancellationRequested();
        var current = await properties.ReadAsync(new DocumentNodeContext(identities.DocumentId), identities.DocumentId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return current is not null && current.ActorId == actorId;
    }
}
