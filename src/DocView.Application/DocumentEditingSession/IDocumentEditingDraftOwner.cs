namespace DocView.Application;

/// <summary>Borrowed commands and notifications of one shared draft, independent of archive or acquisition identity.</summary>
/// <remarks>Implemented by registry-created owners and used by the common portable editor. Views own each
/// awaited request and subscription, never the underlying session/artifact disposal. This interface grants
/// no save/checkpoint permission; source-specific registries enforce authority and conditional teardown.</remarks>
public interface IDocumentEditingDraftOwner
{
    /// <summary>Actual private draft identity for captured-revision output; never a database key.</summary>
    Guid DraftId { get; }
    /// <summary>Shared session lifetime; borrowers link it without cancelling the owner.</summary>
    CancellationToken Lifetime { get; }
    /// <summary>Queues a typed action; completion observes authority, cancellation and any mutation outcome.</summary>
    Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token);
    /// <summary>Lends a coalesced state stream whose registration the requesting view must dispose.</summary>
    DocumentEditingSubscription Subscribe();
}
