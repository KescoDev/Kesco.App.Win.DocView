using DocView.Domain;

namespace DocView.Application;

/// <summary>Управляемые передачи оконным операциям после проверенного реального завершения сохранения и проверки текущих исполнителя и документа.</summary>
/// <remarks>Platform composition supplies actual finite window/navigation/form workflows. Handoffs cannot
/// save the file again, mutate an unrelated draft, or treat an opened form as a persisted server result.
/// Message completion distinguishes confirmed dispatch, explicit user cancel and uncertain/failed dispatch.</remarks>
public interface IDocumentSaveDesktopActions
{
    /// <summary>Регистрирует окно сохранённого документа; завершение означает передачу владения, а не последующее закрытие пользователем.</summary>
    Task<DocumentSaveIssue> OpenWindowAsync(DocumentSaveIdentities identities, CancellationToken token);
    /// <summary>Владеет существующим редактором сообщения и дожидается его, включая отмену и дочерние окна списков рассылки.</summary>
    Task<DocumentSaveMessageResult> ComposeMessageAsync(int actorId, DocumentSaveIdentities identities, bool forced, CancellationToken token);
    /// <summary>Ставит отмену устаревших данных и необязательную навигацию в очередь по зафиксированным сохранённым идентификаторам и текущему контексту.</summary>
    Task<DocumentSaveIssue> RefreshAndNavigateAsync(DocumentSaveIdentities identities, bool navigate, CancellationToken token);
    /// <summary>Передаёт владение обычной или подчинённой формой существующей операции форм без утверждения о сохранении.</summary>
    Task<DocumentSaveIssue> OpenFormAsync(DocumentSaveIdentities identities, bool slave, CancellationToken token);
}

/// <summary>Реальные необязательные действия сохранения на основе существующих операций Work, свойств и управляемых передач оконным операциям.</summary>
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

    /// <summary>Связывает реальные операции с одним подтверждённым исполнителем; создание объекта не обращается к поставщику.</summary>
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
        // Обычное проверенное подтверждение записи сохраняется при поздней отмене вызывающего; автоматического повтора нет.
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

    /// <summary>Повторно проверяет точный реальный документ и подтверждённого исполнителя; числовые идентификаторы сами по себе не дают полномочий.</summary>
    private async Task<bool> IsCurrentAsync(DocumentSaveIdentities identities, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(identities); identities.Validate(); token.ThrowIfCancellationRequested();
        var current = await properties.ReadAsync(new DocumentNodeContext(identities.DocumentId), identities.DocumentId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return current is not null && current.ActorId == actorId;
    }
}
