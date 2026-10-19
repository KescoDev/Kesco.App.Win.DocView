using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Ограниченное искусственное меню лиц документа; вызывающая сторона явно предоставляет разрешённые принадлежности Work.</summary>
public sealed partial class SimulatedCatalogStore : IDocumentPeopleReader
{
    /// <summary>Заимствованный источник Work стенда во владении сборки зависимостей; отсутствие запрещает чтение Work вместо выдуманной принадлежности.</summary>
    public IArchiveReader? WorkSource {get;init;}
    /// <summary>Заимствованное чтение поиска, подключённое сборкой зависимостей до навигации; отсутствие означает недоступность контекста поиска.</summary>
    public ISearchResultsReader? SearchSource {get;set;}
    /// <summary>Заимствованный общий источник стенда; каждая карточка и поиск перепроверяют его отдельную общую область.</summary>
    public ISharedFolderStore? SharedSource {get;set;}
    /// <inheritdoc />
    public async Task<LookupPage> ReadDocumentPeopleAsync(DocumentReadContext context,int documentId,PageRequest page,CancellationToken token)
    {
        bool workAllowed=context is WorkDocumentContext workContext&&WorkSource is {} source&&
            await source.GetDocumentAsync(workContext.Folder,documentId,token) is not null;
        bool searchAllowed=context is SearchResultsContext search&&SearchSource is {} searchSource&&
            await searchSource.ReadDetailsAsync(search,documentId,token) is not null;
        bool sharedAllowed=context is SharedDocumentContext shared&&SharedSource is {} sharedSource&&await sharedSource.ReadDocumentAsync(shared.Folder,documentId,token) is not null;
        await gate.WaitAsync(token);try
        {
            var doc=documents.SingleOrDefault(x=>x.Row.DocumentId==documentId);
            bool allowed=context switch
            {
                CatalogDocumentContext catalog=>Eligible(catalog.Path,catalog.Preferences).Any(x=>x.Row.DocumentId==documentId)&&preferences==catalog.Preferences,
                DocumentNodeContext node=>documents.Any(x=>x.Row.DocumentId==node.RootDocumentId)&&(node.RootDocumentId==documentId||RelatedIds(node.RootDocumentId,node.Direction).Contains(documentId)),
                WorkDocumentContext=>workAllowed,
                SearchResultsContext=>searchAllowed,
                SharedDocumentContext=>sharedAllowed,
                _=>false
            };
            if(!allowed||doc is null)return new([],false);
            var ids=doc.People.ToHashSet();var rows=Entries(LookupKind.Person).Where(x=>ids.Contains(x.Id))
                .OrderBy(x=>x.Caption,StringComparer.Ordinal).ThenBy(x=>x.Id).Skip(page.Offset).Take(page.Size+1).ToArray();
            return new(rows.Take(page.Size).ToArray(),rows.Length>page.Size);
        }
        finally{gate.Release();}
    }
}
