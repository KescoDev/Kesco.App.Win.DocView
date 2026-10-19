using DocView.Domain;

namespace DocView.Application;

/// <summary>Определяет не более двух уведомлений о документах для зафиксированного источника чтения прямой связи.</summary>
/// <remarks>Window subscription/routing calls this helper. IDs are hints only; every refresh still revalidates
/// the complete context through its Application reader. Root/source changes can revoke a target even when
/// the target itself did not change. Catalog/work/shared contexts depend on their displayed document here;
/// global employee/reconciliation hints cover their broader state.</remarks>
public static class DocumentNotificationDependencies
{
    /// <summary>Возвращает различные положительные идентификаторы отображаемого документа и опоры прямой связи; полномочия не расширяет.</summary>
    public static IReadOnlyList<int> For(DocumentReadContext context,int displayedDocumentId)
    {
        ArgumentNullException.ThrowIfNull(context);ArgumentOutOfRangeException.ThrowIfNegativeOrZero(displayedDocumentId);
        int anchor=context switch{DocumentNodeContext node=>node.RootDocumentId,SearchLinkedPreviewContext linked=>linked.SourceDocumentId,_=>displayedDocumentId};
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(anchor);
        return anchor==displayedDocumentId?[displayedDocumentId]:[anchor,displayedDocumentId];
    }
}
