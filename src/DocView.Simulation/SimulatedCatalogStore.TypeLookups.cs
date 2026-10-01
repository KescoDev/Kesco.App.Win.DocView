using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Stand type chooser facts; never filters the directory by the synthetic document population or current organization.</summary>
/// <remarks>Named types and explicit SynonymGroup parents emulate DocTypeDALC relations. Ordinal comparison is a
/// simulator substitute, not proof of SQL collation/localization. Immutable copied facts need no write gate.</remarks>
public sealed partial class SimulatedCatalogStore : ITypeLookupReader
{
    /// <inheritdoc />
    public Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section,int? parentId,string text,PageRequest page,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();int? synonymParent=types.FirstOrDefault(x=>x.Id==parentId)?.Parent;
        bool unnamed=types.Any(x=>x.Id==synonymParent&&x.SynonymGroup);
        var rows=OrderedNamedTypes().Where(x=>section switch
        {DocumentTypeLookupSection.All=>true,DocumentTypeLookupSection.Children=>x.Parent==parentId,
         DocumentTypeLookupSection.Similar=>unnamed&&x.Parent==synonymParent&&x.Id!=parentId,_=>throw new ArgumentOutOfRangeException(nameof(section))})
            .Where(x=>x.Caption.Contains(text,StringComparison.OrdinalIgnoreCase)).Skip(page.Offset).Take(page.Size+1).Select(x=>new LookupEntry(x.Id,x.Caption)).ToArray();
        return Task.FromResult(new LookupPage(rows.Take(page.Size).ToArray(),rows.Length>page.Size));
    }
    /// <inheritdoc />
    public Task<int?> LocateTypeLookupAsync(int typeId,CancellationToken token)
    {token.ThrowIfCancellationRequested();int index=OrderedNamedTypes().ToList().FindIndex(x=>x.Id==typeId);return Task.FromResult<int?>(index<0?null:index/100*100);}
    /// <inheritdoc />
    public Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids,CancellationToken token)
    {token.ThrowIfCancellationRequested();if(ids.Count>100||ids.Any(x=>x<=0)||ids.Distinct().Count()!=ids.Count)throw new ArgumentException("Invalid type identity page.");
     return Task.FromResult<IReadOnlyList<LookupEntry>>(types.Where(x=>ids.Contains(x.Id)&&!string.IsNullOrEmpty(x.Caption)).Select(x=>new LookupEntry(x.Id,x.Caption)).ToArray());}
    private IOrderedEnumerable<SimulatedCatalogType> OrderedNamedTypes()=>types.Where(x=>!x.SynonymGroup&&!string.IsNullOrEmpty(x.Caption)).OrderBy(x=>x.Caption,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.Id);
    /// <inheritdoc />
    public Task<bool> HasTypeChildrenAsync(int typeId,CancellationToken token)
    {token.ThrowIfCancellationRequested();ArgumentOutOfRangeException.ThrowIfNegativeOrZero(typeId);return Task.FromResult(types.Any(x=>x.Parent==typeId));}
}
