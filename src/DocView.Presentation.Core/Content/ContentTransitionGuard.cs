using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Зафиксированный пользовательский переход варианта, независимый от WPF и будущих ресурсов редактора изображений.</summary>
/// <remarks>B10 is read-only. B12 supplies an edit-session guard implementing legacy PromptToSaveCurrentImage
/// save/discard/cancel before replacing the variant. External authorization invalidation must still clear pixels
/// immediately; preserving a detached dirty edit is the future editor owner's separate responsibility.</remarks>
public sealed record ContentVariantTransition(DocumentReadContext Context,int DocumentId,DocumentContentKey Current,
    DocumentContentKey Target,DocumentImageMetadata? CurrentRevision);

/// <summary>Независимая асинхронная защита вызывается перед явной заменой варианта, до уничтожения старого содержимого.</summary>
public interface IContentTransitionGuard
{
    /// <summary>Возвращает true после разрешённого перехода, сохранения или отказа от изменений, false при отмене; вызывающий владеет задачей и ожидает её.</summary>
    /// <remarks>Called on the presentation context, no Dispatcher requirement. Implementations must propagate
    /// cancellation, observe errors and own any prompt/save work. The preview serializes requests and rejects
    /// stale completion. No hidden modal synchronization or implicit save is permitted.</remarks>
    Task<bool> CanLeaveAsync(ContentVariantTransition transition,CancellationToken token);
}

/// <summary>Политика просмотра для чтения: отображаемое представление не имеет несохранённых изменений документа для подтверждения или сохранения.</summary>
internal sealed class ReadOnlyContentTransitionGuard:IContentTransitionGuard
{
    public Task<bool> CanLeaveAsync(ContentVariantTransition transition,CancellationToken token)
    {token.ThrowIfCancellationRequested();return Task.FromResult(true);}
}
