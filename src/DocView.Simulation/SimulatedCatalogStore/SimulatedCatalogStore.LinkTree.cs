using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явная искусственная прямая связь для исходной группировки MenuList по полю и типу и постоянного идентификатора листа.</summary>
public sealed record SimulatedDocumentLink(int Id,int Basis,int Result,int? FieldId=null,int Order=0);
/// <summary>Именованное искусственное поле документа, не выведенное из рабочих метаданных.</summary>
public sealed record SimulatedDocumentField(int Id,int TypeId,string Caption,int Order=0);

/// <summary>Постраничная группировка MenuList только стенда по явным разрешённым документам и прямым связям.</summary>
public sealed partial class SimulatedCatalogStore : IDocumentLinkTreeReader
{
    private IReadOnlyList<SimulatedDocumentLink> linkFacts=[];
    private IReadOnlyList<SimulatedDocumentField> fields=[];
    /// <summary>Необязательные полные сведения связей; при наличии заменяют парные сведения графа того же стенда.</summary>
    public IReadOnlyList<SimulatedDocumentLink> LinkFacts {get=>linkFacts;init=>linkFacts=Array.AsReadOnly(value.ToArray());}
    /// <summary>Собственный каталог полей группировки всплывающего списка; при отсутствии тестовых данных связей полей нет.</summary>
    public IReadOnlyList<SimulatedDocumentField> Fields {get=>fields;init=>fields=Array.AsReadOnly(value.ToArray());}
    private IReadOnlyList<SimulatedDocumentLink> EffectiveLinks=>LinkFacts.Count>0?LinkFacts:pairLinkFacts;
    /// <inheritdoc />
    public async Task<bool> HasDirectLinksAsync(DocumentReadContext context,int documentId,CancellationToken token)
    {
        var bases=await ReadLinkTreeAsync(context,documentId,CatalogLinkDirection.Bases,null,new(),new(0,1),token);
        if(bases.Items.Count>0)return true;
        var results=await ReadLinkTreeAsync(context,documentId,CatalogLinkDirection.Results,null,new(),new(0,1),token);return results.Items.Count>0;
    }
    /// <inheritdoc />
    public async Task<DocumentLinkTreePage> ReadLinkTreeAsync(DocumentReadContext context,int documentId,CatalogLinkDirection direction,
        DocumentLinkNodeKey? parent,DocumentLinkViewPreferences preferences,PageRequest page,CancellationToken token)
    {
        bool workAllowed=context is WorkDocumentContext work&&WorkSource is {} source&&await source.GetDocumentAsync(work.Folder,documentId,token) is not null;
        bool searchAllowed=context is SearchResultsContext search&&SearchSource is {} searchSource&&await searchSource.ReadDetailsAsync(search,documentId,token) is not null;
        bool sharedAllowed=context is SharedDocumentContext shared&&SharedSource is {} sharedSource&&await sharedSource.ReadDocumentAsync(shared.Folder,documentId,token) is not null;
        await gate.WaitAsync(token);try
        {
            if(direction is not(CatalogLinkDirection.Bases or CatalogLinkDirection.Results))throw new ArgumentException("Invalid direction.");
            bool allowed=context switch
            {
                CatalogDocumentContext catalog=>this.preferences==catalog.Preferences&&Eligible(catalog.Path,catalog.Preferences).Any(x=>x.Row.DocumentId==documentId),
                DocumentNodeContext node=>documents.Any(x=>x.Row.DocumentId==node.RootDocumentId)&&(node.RootDocumentId==documentId||RelatedIds(node.RootDocumentId,node.Direction).Contains(documentId)),
                WorkDocumentContext=>workAllowed,SearchResultsContext=>searchAllowed,SharedDocumentContext=>sharedAllowed,_=>false
            };
            if(!allowed)return new([],false);
            var related=EffectiveLinks.Where(x=>direction==CatalogLinkDirection.Bases?x.Result==documentId:x.Basis==documentId)
                .Select(x=>(Link:x,Doc:documents.SingleOrDefault(d=>d.Row.DocumentId==(direction==CatalogLinkDirection.Bases?x.Basis:x.Result))?.Row))
                .Where(x=>x.Doc is not null).Select(x=>(x.Link,Doc:x.Doc!)).ToArray();
            var nodes=new List<(DocumentLinkTreeItem Node,int Level,int Order,DateTime? Date)>();
            if(parent is null)
            {
                foreach(var field in Fields.Where(x=>related.Any(r=>r.Link.FieldId==x.Id)))
                {
                    string caption=direction==CatalogLinkDirection.Bases?"поле "+field.Caption:
                        (types.FirstOrDefault(x=>x.Id==field.TypeId)?.Caption??"")+" поле "+field.Caption;
                    nodes.Add((new(new(DocumentLinkNodeKind.Field,field.Id),caption,null,true),0,field.Order,null));
                }
                var unfield=related.Where(x=>x.Link.FieldId is null).ToArray();
                if(unfield.Length>=preferences.TypeGroupingThreshold)
                    foreach(var group in unfield.GroupBy(x=>x.Doc.TypeId))nodes.Add((new(new(DocumentLinkNodeKind.Type,group.Key),group.First().Doc.TypeName,null,true),1,0,null));
                else foreach(var row in unfield)Leaf(row.Link,row.Doc);
            }
            else
            {
                foreach(var row in related.Where(x=>parent.Kind==DocumentLinkNodeKind.Field?x.Link.FieldId==parent.Id:
                    parent.Kind==DocumentLinkNodeKind.Type&&x.Link.FieldId is null&&x.Doc.TypeId==parent.Id))Leaf(row.Link,row.Doc);
            }
            void Leaf(SimulatedDocumentLink link,CatalogDocument doc)
            {
                var item=new DocumentLinkTreeItem(new(DocumentLinkNodeKind.Document,link.Id),"",doc.DocumentId,false)
                    {Document=new(doc.DocumentId,doc.Title,doc.TypeName,doc.Number,doc.DocumentDate,doc.Description)};
                nodes.Add((item,1,link.Order,doc.DocumentDate));
            }
            var ordered=nodes.OrderBy(x=>x.Level).ThenBy(x=>parent?.Kind==DocumentLinkNodeKind.Type&&preferences.Sort==1?x.Date:null)
                .ThenByDescending(x=>parent?.Kind==DocumentLinkNodeKind.Type&&preferences.Sort==2?x.Date:null)
                .ThenBy(x=>parent?.Kind!=DocumentLinkNodeKind.Type||preferences.Sort==0?x.Order:0)
                .ThenBy(x=>x.Node.Key.Kind==DocumentLinkNodeKind.Type?x.Node.Caption:"",StringComparer.Ordinal).ThenBy(x=>x.Node.Key.Id)
                .Skip(page.Offset).Take(page.Size+1).Select(x=>x.Node).ToArray();
            return new(ordered.Take(page.Size).ToArray(),ordered.Length>page.Size);
        }
        finally{gate.Release();}
    }
}
