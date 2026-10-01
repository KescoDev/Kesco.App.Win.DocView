using DocView.Domain;

namespace DocView.Application;

/// <summary>Type chooser directory, separate from archive folders whose organization/date/document filters would omit valid choices.</summary>
/// <remarks>Used by B09 SelectTypeDialog replacement. All methods are read-only and preserve caller cancellation;
/// providers localize names and page in deterministic caption/ID order. No settings initialization or synonym snapshot writes.</remarks>
public interface ITypeLookupReader
{
    /// <summary>Reads one named-type, direct-child or unnamed-parent synonym page; parent is required for related sections.</summary>
    Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section,int? parentId,string text,PageRequest page,CancellationToken token);
    /// <summary>Tests existence of any immediate child, including unnamed groups omitted from visible lists; controls the source default C checkbox.</summary>
    Task<bool> HasTypeChildrenAsync(int typeId,CancellationToken token);
    /// <summary>Locates a named type's main-list page for related-item double-click navigation; null means it is no longer selectable.</summary>
    Task<int?> LocateTypeLookupAsync(int typeId,CancellationToken token);
    /// <summary>Resolves at most 100 original selected IDs, including unnamed groups; missing IDs remain absent, never replaced.</summary>
    Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids,CancellationToken token);
}
