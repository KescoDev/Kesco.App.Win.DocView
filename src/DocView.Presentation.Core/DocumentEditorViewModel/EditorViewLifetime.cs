using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Editor view adapter; archive views still delegate every lifetime decision to their original protected host.</summary>
public interface IEditorViewLifetime : IAsyncDisposable
{
    /// <summary>Actual private draft owner.</summary>
    IDocumentEditingDraftOwner DraftOwner { get; }
    /// <summary>Owned state publication subscription.</summary>
    DocumentEditingSubscription Subscription { get; }
    /// <summary>Archive capture, absent for external files.</summary>
    DocumentEditingOwnerKey? ArchiveKey { get; }
    /// <summary>Actual registered acquisition, absent for external files.</summary>
    AcquiredFaxDocumentSaveSource? Acquisition { get; }
    /// <summary>Whether the conditional close succeeded.</summary>
    bool IsReleased { get; }
    /// <summary>Reviews dirty state before the captured navigation or close.</summary>
    Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token);
    /// <summary>Reviews archive signing; local files grant no signing rights.</summary>
    Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token);
}

internal sealed class HostedEditorViewLifetime(DocumentEditingViewLease view) : IEditorViewLifetime
{
    public IDocumentEditingDraftOwner DraftOwner => view.DraftOwner;
    public DocumentEditingSubscription Subscription => view.Subscription;
    public DocumentEditingOwnerKey? ArchiveKey => view.DraftOwner is DocumentEditingOwner owner ? owner.Key : view.ArchiveKey;
    public AcquiredFaxDocumentSaveSource? Acquisition => view.Acquisition;
    public bool IsReleased => view.IsReleased;
    public Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token) => view.PrepareLeaveAsync(reason, token);
    public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => view.PrepareSignatureAsync(token);
    public ValueTask DisposeAsync() => view.DisposeAsync();
}

/// <summary>Owns one local-file editor; navigation/close cannot discard changed pages without a captured explicit decision.</summary>
public sealed class LocalEditorViewLifetime : IEditorViewLifetime
{
    private readonly LocalDocumentEditingOwner owner;
    private readonly IEditingDraftInteraction interaction;
    /// <summary>Transfers one local owner into a view with an explicit dirty-draft interaction.</summary>
    public LocalEditorViewLifetime(LocalDocumentEditingOwner owner, IEditingDraftInteraction interaction)
    { this.owner = owner; this.interaction = interaction; Subscription = owner.Subscribe(); }
    /// <inheritdoc />
    public IDocumentEditingDraftOwner DraftOwner => owner;
    /// <inheritdoc />
    public DocumentEditingSubscription Subscription { get; }
    /// <inheritdoc />
    public DocumentEditingOwnerKey? ArchiveKey => null;
    /// <inheritdoc />
    public AcquiredFaxDocumentSaveSource? Acquisition => null;
    /// <inheritdoc />
    public bool IsReleased { get; private set; }
    /// <inheritdoc />
    public async Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token)
    {
        if (IsReleased) return new(true);
        var state = (await owner.ExecuteAsync(new ReadEditingState(), token)).State;
        if (state is null) return new(false, "Состояние редактора недоступно.");
        bool discard = false;
        if (state.Graph.IsDirty)
        {
            var choice = await interaction.ReviewAsync(new(null, state, reason, false), token);
            if (choice != EditingDraftChoice.Discard) return new(false);
            discard = true;
        }
        if (!await owner.CloseAsync(state.Graph.Revision, discard, token)) return new(false, "Черновик изменился. Повторите действие.");
        IsReleased = true; return new(true);
    }
    /// <inheritdoc />
    public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => Task.FromResult(new EditingHostDecision(false));
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (IsReleased) return;
        var decision = await PrepareLeaveAsync(EditingLeaveReason.WindowClose, CancellationToken.None);
        if (!decision.Allowed) throw new DocumentContentException("Несохранённые изменения файла сохранены в редакторе.");
    }
}
