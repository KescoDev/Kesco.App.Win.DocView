using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Captured user variant transition, detached from WPF and any future image editor resource.</summary>
/// <remarks>B10 is read-only. B12 supplies an edit-session guard implementing legacy PromptToSaveCurrentImage
/// save/discard/cancel before replacing the variant. External authorization invalidation must still clear pixels
/// immediately; preserving a detached dirty edit is the future editor owner's separate responsibility.</remarks>
public sealed record ContentVariantTransition(DocumentReadContext Context,int DocumentId,DocumentContentKey Current,
    DocumentContentKey Target,DocumentImageMetadata? CurrentRevision);

/// <summary>Portable asynchronous guard invoked before an explicit variant replacement, never after old content is destroyed.</summary>
public interface IContentTransitionGuard
{
    /// <summary>Returns true after permitted/saved/discarded navigation, false on Cancel; caller owns/awaits the task.</summary>
    /// <remarks>Called on the presentation context, no Dispatcher requirement. Implementations must propagate
    /// cancellation, observe errors and own any prompt/save work. The preview serializes requests and rejects
    /// stale completion. No hidden modal synchronization or implicit save is permitted.</remarks>
    Task<bool> CanLeaveAsync(ContentVariantTransition transition,CancellationToken token);
}

/// <summary>B10 policy: a read-only rendition has no unsaved document mutation to confirm or save.</summary>
internal sealed class ReadOnlyContentTransitionGuard:IContentTransitionGuard
{
    public Task<bool> CanLeaveAsync(ContentVariantTransition transition,CancellationToken token)
    {token.ThrowIfCancellationRequested();return Task.FromResult(true);}
}
