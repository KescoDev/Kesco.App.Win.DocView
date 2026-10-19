using DocView.Domain;

namespace DocView.Application;

/// <summary>Контракт чтения исходного MenuList; каждый вызов проверяет доступ к области источника и прямым адресатам.</summary>
public interface IDocumentLinkTreeReader
{
    /// <summary>Проверяет доступность исходной кнопки, не загружая названия, группы и содержимое документов.</summary>
    Task<bool> HasDirectLinksAsync(DocumentReadContext context,int documentId,CancellationToken token);
    /// <summary>Читает страницу прямых групп или конечных элементов одного направления; parent равен null для корня либо задаёт точную группу поля и типа.</summary>
    /// <remarks>Owns all dependency resources; returns detached data. No recursive graph materialization or writes.</remarks>
    Task<DocumentLinkTreePage> ReadLinkTreeAsync(DocumentReadContext context,int documentId,CatalogLinkDirection direction,
        DocumentLinkNodeKey? parent,DocumentLinkViewPreferences preferences,PageRequest page,CancellationToken token);
}
