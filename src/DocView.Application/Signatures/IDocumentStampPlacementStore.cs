using DocView.Domain;

namespace DocView.Application;

/// <summary>Закрытые сведения подтверждённого просмотра, которые поставщик обязан атомарно перепроверить до вставки штампа БД.</summary>
/// <remarks>Regular definition bytes/caption are exact immutable captured values, never logged. Internal marks
/// have neither. StoredPageRotation is independent of temporary viewport rotation. This record does not prove
/// that an editing session was saved; Application must supply a clean source or actual B13 save receipt.</remarks>
/// <param name="StoredPageRotation">Fresh page rotation held stable through the provider transaction.</param>
/// <param name="DefinitionBytes">Exact authorized immutable regular stamp bytes; empty for internal marks.</param>
/// <param name="DefinitionCaption">Exact localized regular choice caption; null for internal marks.</param>
/// <param name="RestoreHistoricalGeometry">Explicit own-history restore retains original Zoom/requested angle instead of initial 100/0.
/// This is not an authority override: source/actor/definition/server guards still apply.</param>
public sealed record DocumentStampWriteGuard(int StoredPageRotation, ReadOnlyMemory<byte> DefinitionBytes, string? DefinitionCaption,
    bool RestoreHistoricalGeometry = false);

/// <summary>Вставка штампа существующего изображения одной транзакцией с точными проверками выбранного оформления и координат страницы.</summary>
/// <remarks>Caller owns the task and immutable input through completion. Provider independently rechecks all
/// B11 source/authority/signature facts and guards under locks, preserves server triggers, and returns actual
/// actor/identity/time/angle. No automatic retry: an uncertain receipt must be reconciled. No file save is performed.</remarks>
public interface IDocumentStampPlacementStore
{
    /// <summary>Вставляет или восстанавливает один обычный штамп или ДСП для фактического исполнителя; отказ проверок не меняет данные.</summary>
    Task<DocumentSignatureReceipt> AddStampAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent,
        DocumentStampWriteGuard guard, CancellationToken token);
}
