using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Адаптер представления редактора; архивные представления по-прежнему передают каждое решение о времени жизни исходному защищённому узлу.</summary>
public interface IEditorViewLifetime : IAsyncDisposable
{
    /// <summary>Фактический владелец закрытого черновика.</summary>
    IDocumentEditingDraftOwner DraftOwner { get; }
    /// <summary>Принадлежащая владельцу подписка публикации состояния.</summary>
    DocumentEditingSubscription Subscription { get; }
    /// <summary>Фиксация архивного источника, отсутствующая для внешних файлов.</summary>
    DocumentEditingOwnerKey? ArchiveKey { get; }
    /// <summary>Фактическое зарегистрированное получение, отсутствующее для внешних файлов.</summary>
    AcquiredFaxDocumentSaveSource? Acquisition { get; }
    /// <summary>Указывает успех условного закрытия.</summary>
    bool IsReleased { get; }
    /// <summary>Проверяет несохранённые изменения до зафиксированной навигации или закрытия.</summary>
    Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token);
    /// <summary>Проверяет архивное подписание; локальные файлы не дают прав подписи.</summary>
    Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token);
}

internal sealed class HostedEditorViewLifetime(DocumentEditingViewLease view) : IEditorViewLifetime
{
    public IDocumentEditingDraftOwner DraftOwner => view.DraftOwner;
    public DocumentEditingSubscription Subscription => view.Subscription;
    public DocumentEditingOwnerKey? ArchiveKey => view.ArchiveKey;
    public AcquiredFaxDocumentSaveSource? Acquisition => view.Acquisition;
    public bool IsReleased => view.IsReleased;
    public Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token) => view.PrepareLeaveAsync(reason, token);
    public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => view.PrepareSignatureAsync(token);
    public ValueTask DisposeAsync() => view.DisposeAsync();
}

/// <summary>Владеет одним редактором локального файла; навигация и закрытие не могут отбросить изменённые страницы без зафиксированного явного решения.</summary>
public sealed class LocalEditorViewLifetime : IEditorViewLifetime
{
    private readonly LocalDocumentEditingOwner owner;
    private readonly IEditingDraftInteraction interaction;
    /// <summary>Передаёт одного локального владельца представлению с явным взаимодействием о несохранённом черновике.</summary>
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
