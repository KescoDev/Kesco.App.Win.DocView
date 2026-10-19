namespace DocView.Domain;

/// <summary>Зафиксированный контекст доступа общего представления документа, независимый от средств интерфейса и СУБД.</summary>
/// <remarks>Providers recheck this context on every image/message read. A catalog document never acquires
/// a fabricated work membership merely because both contexts share a grid and viewer.
/// SharedDocumentContext captures incoming-folder authority separately from normal Work/substitution.</remarks>
public abstract record DocumentReadContext;

/// <summary>Чтение документа с требованием текущей принадлежности разрешённой рабочей папке сотрудника.</summary>
public sealed record WorkDocumentContext(WorkFolderKey Folder) : DocumentReadContext;

/// <summary>Чтение документа с требованием зафиксированных организации, дат и сгруппированного архивного пути.</summary>
/// <remarks>Changing persisted catalog preferences invalidates this snapshot; it must not broaden into an unrestricted read.</remarks>
public sealed record CatalogDocumentContext(CatalogPath Path, CatalogPreferences Preferences) : DocumentReadContext;

/// <summary>Разрешённый корень закреплённого документа или одна группа прямых связей без выдуманной принадлежности каталогу и рабочему списку.</summary>
/// <remarks>A provider requires a visible root and a visible target which is either that root or linked in the captured direction.</remarks>
public sealed record DocumentNodeContext(int RootDocumentId, CatalogLinkDirection Direction=CatalogLinkDirection.Both) : DocumentReadContext;
