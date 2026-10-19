namespace DocView.Application;

/// <summary>Заимствованные команды и уведомления одного общего черновика, независимые от архивной идентичности и идентичности получения.</summary>
/// <remarks>Implemented by registry-created owners and used by the common portable editor. Views own each
/// awaited request and subscription, never the underlying session/artifact disposal. This interface grants
/// no save/checkpoint permission; source-specific registries enforce authority and conditional teardown.</remarks>
public interface IDocumentEditingDraftOwner
{
    /// <summary>Фактический закрытый идентификатор черновика для вывода зафиксированной версии; не ключ БД.</summary>
    Guid DraftId { get; }
    /// <summary>Общий срок жизни сеанса; заимствующие стороны связывают его со своей работой, не отменяя владельца.</summary>
    CancellationToken Lifetime { get; }
    /// <summary>Ставит типизированное действие в очередь; завершение отражает полномочия, отмену и результат изменения.</summary>
    Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token);
    /// <summary>Предоставляет поток объединённых состояний; запрашивающее представление обязано освободить регистрацию.</summary>
    DocumentEditingSubscription Subscribe();
}
