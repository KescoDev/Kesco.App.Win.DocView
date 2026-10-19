using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Искусственные настройки DocumentNode владельца и видимость прямых связей, отдельные от принадлежности работе и каталогу.</summary>
public sealed partial class SimulatedCatalogStore : IPinnedDocumentStore
{
    private PinnedDocumentSettings? pins;
    private HashSet<int> RelatedIds(int id,CatalogLinkDirection direction)=>EffectiveLinks.SelectMany(link=>
        (direction is CatalogLinkDirection.Bases or CatalogLinkDirection.Both &&link.Result==id?new[]{link.Basis}:[])
        .Concat(direction is CatalogLinkDirection.Results or CatalogLinkDirection.Both &&link.Basis==id?new[]{link.Result}:[])).ToHashSet();
    /// <inheritdoc />
    public async Task<PinnedDocumentSettings?> ReadPinnedAsync(CancellationToken token)
    {await gate.WaitAsync(token);try{return pins;}finally{gate.Release();}}
    /// <inheritdoc />
    public Task<IReadOnlyList<CatalogDocument>> ReadPinnedRowsAsync(PinnedDocumentSettings settings,CancellationToken token)
    {token.ThrowIfCancellationRequested();return Task.FromResult<IReadOnlyList<CatalogDocument>>(documents.Where(x=>settings.DocumentIds.Contains(x.Row.DocumentId)).OrderBy(x=>x.Row.DocumentId).Select(x=>x.Row).ToArray());}
    /// <inheritdoc />
    public Task<DocumentDetails?> ReadNodeDetailsAsync(DocumentNodeContext context,int id,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();var doc=documents.SingleOrDefault(x=>x.Row.DocumentId==id);
        if(doc is null||!documents.Any(x=>x.Row.DocumentId==context.RootDocumentId)||id!=context.RootDocumentId&&!RelatedIds(context.RootDocumentId,context.Direction).Contains(id))return Task.FromResult<DocumentDetails?>(null);
        var row=doc.Row;DateTime date=doc.ArchivedAt.FirstOrDefault();return Task.FromResult<DocumentDetails?>(new(id,row.Title,row.TypeName,row.Number,row.DocumentDate,row.Description,doc.Protection,row.MainImageId,date,date));
    }
    /// <inheritdoc />
    public async Task<CatalogWriteReceipt> SavePinnedAsync(PinnedDocumentSettings value,PinnedDocumentSettings expected,CancellationToken token)
    {
        PinnedDocumentSettings.ValidateEdit(value,expected);
        await gate.WaitAsync(token);try
        {
            if(pins?.Original!=expected.Original)return new(CatalogWriteOutcome.ContextChanged);
            if(value.DocumentIds.Except(expected.DocumentIds).Any(id=>!documents.Any(doc=>doc.Row.DocumentId==id)))return new(CatalogWriteOutcome.PathMissing);
            if(BeforeCommit is {} hook)await hook(token);token.ThrowIfCancellationRequested();pins=value;return new(CatalogWriteOutcome.Completed,1);
        }finally{gate.Release();}
    }
}
