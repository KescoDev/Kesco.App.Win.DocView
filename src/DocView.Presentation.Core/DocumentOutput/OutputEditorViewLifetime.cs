using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>View of one output-only draft; the workspace drains/discards its copy after all transports release it.</summary>
public sealed class OutputEditorViewLifetime : IEditorViewLifetime
{
    private readonly OutputEditingOwner owner;
    /// <summary>Borrows the independently owned output draft, preserving its original archive identity.</summary>
    public OutputEditorViewLifetime(OutputEditingOwner owner)
    { this.owner = owner; Subscription = owner.Subscribe(); }
    /// <inheritdoc />
    public IDocumentEditingDraftOwner DraftOwner => owner;
    /// <inheritdoc />
    public DocumentEditingSubscription Subscription { get; }
    /// <inheritdoc />
    public DocumentEditingOwnerKey? ArchiveKey => owner.Archive is { } access ? new(access.Origin, access.Image) : null;
    /// <inheritdoc />
    public AcquiredFaxDocumentSaveSource? Acquisition => null;
    /// <inheritdoc />
    public bool IsReleased { get; private set; }
    /// <inheritdoc />
    public Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(new EditingHostDecision(true)); }
    /// <inheritdoc />
    public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => Task.FromResult(new EditingHostDecision(false));
    /// <inheritdoc />
    public ValueTask DisposeAsync() { IsReleased = true; return ValueTask.CompletedTask; }
}
