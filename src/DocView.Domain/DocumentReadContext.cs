namespace DocView.Domain;

/// <summary>Captured authorization context for the shared document surface, independent of a UI framework or DBMS.</summary>
/// <remarks>Providers recheck this context on every image/message read. A catalog document never acquires
/// a fabricated work membership merely because both contexts share a grid and viewer.
/// SharedDocumentContext captures incoming-folder authority separately from normal Work/substitution.</remarks>
public abstract record DocumentReadContext;

/// <summary>Document read requiring current membership in an authorized employee's work folder.</summary>
public sealed record WorkDocumentContext(WorkFolderKey Folder) : DocumentReadContext;

/// <summary>Document read requiring the captured organization, dates and grouped archive path.</summary>
/// <remarks>Changing persisted catalog preferences invalidates this snapshot; it must not broaden into an unrestricted read.</remarks>
public sealed record CatalogDocumentContext(CatalogPath Path, CatalogPreferences Preferences) : DocumentReadContext;

/// <summary>Authorized pinned-document root or one direct-link group, without inventing catalog/work membership.</summary>
/// <remarks>A provider requires a visible root and a visible target which is either that root or linked in the captured direction.</remarks>
public sealed record DocumentNodeContext(int RootDocumentId, CatalogLinkDirection Direction=CatalogLinkDirection.Both) : DocumentReadContext;
