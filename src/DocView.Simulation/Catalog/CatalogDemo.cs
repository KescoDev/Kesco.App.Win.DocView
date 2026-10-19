using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явные стендовые данные каталога, общие для демонстрационного подключения и сценариев имитатора.</summary>
/// <remarks>No production discovery, fallback or permissions are implied. All documents/directory names are synthetic.</remarks>
public static class CatalogDemo
{
    /// <summary>Одна неизменная иерархия типов, общая для адаптеров архива, выбора и поиска найденного на стенде.</summary>
    public static IReadOnlyList<SimulatedCatalogType> TypeFacts {get;}=Array.AsReadOnly(new SimulatedCatalogType[]
    {new(1,null,"Договор"),new(2,1,"Приложение к договору"),new(3,null,"Тестовая группа похожих типов",true),new(4,3,"Тестовый акт"),new(5,3,"Тестовый счёт")});
    /// <summary>Те же идентификаторы и родители для имитатора поиска; типы без документов не исчезают из справочника.</summary>
    public static IReadOnlyList<SimulatedDocumentType> SearchTypeFacts {get;}=Array.AsReadOnly(TypeFacts.Select(x=>new SimulatedDocumentType(x.Id,x.Parent,x.SynonymGroup)).ToArray());
    /// <summary>Создаёт 125 документов с разбиением на страницы, вложенные типы, трёх лиц и все фактические виды справочников.</summary>
    /// <returns>A stand store owned and disposed by the composition root after its controller is drained.</returns>
    public static SimulatedCatalogStore Create(IArchiveReader? work=null)
    {
        var lookups=Enum.GetValues<LookupKind>().ToDictionary(kind=>kind,kind=>(IReadOnlyList<LookupEntry>)(kind switch
        {
            LookupKind.CurrentOrganization=>[new(0,"[Все организации]"),new(1,"Тестовая организация"),new(2,"Тестовый контрагент")],
            LookupKind.Person=>[new(1,"Тестовая организация"),new(2,"Тестовый контрагент"),new(3,"Тестовое физическое лицо")],
            LookupKind.DocumentType=>TypeFacts.Where(x=>!x.SynonymGroup).Select(x=>new LookupEntry(x.Id,x.Caption)).ToArray(),
            LookupKind.Employee=>[new(1,"Тестовый оператор"),new(2,"Тестовый получатель"),new(3,"Тестовый сотрудник")],
            _=>[new(1,$"Тестовый справочник {kind} — 1"),new(2,$"Тестовый справочник {kind} — 2")]
        }));
        return new(Enumerable.Range(1,125).Select(i=>new SimulatedCatalogDocument(
            new(1000+i,i==6?2:1,i==6?"Приложение к договору":"Договор",$"Тестовый договор {i:000}",$"Т-{i:000}",
                new DateTime(2026,9,30).AddDays(-i),"Синтетический документ для проверки каталога.",i%3!=1,null,i%5==0?"Б":""),
            (i%3) switch {0=>new[]{1},1=>new[]{1,2},_=>new[]{1,3}},[new DateTime(2026,10,1)],i==125?(byte)1:(byte)0)).ToArray(),
            TypeFacts,lookups,new(1,CatalogGrouping.PersonType),new HashSet<int>{3})
            {Links=[(1001,1002),(1002,1003),(1003,1001),(1001,1006)],WorkSource=work,
             PrintedForms=[new(1,1,"Договор"),new(2,1,"Лист согласования"),new(3,2,"Приложение"),new(4,2,"Лист согласования")],
             StorageDirectory=[new(1,null,"Тестовый архив",1),new(2,1,"Архив договоров",2),new(3,1,"Архив приложений",4)],
             SearchEmployeeDirectory=[new(1,"Тестовый оператор",0,"Тестовый","Оператор","","Test","Operator"),
                new(2,"Тестовый получатель",0,"Тестовый","Получатель","","Test","Recipient"),
                new(3,"Тестовый бывший сотрудник",4,"Тестовый","Бывший","Сотрудник","Test","Former")],
             SearchPersonDirectory=[new(1,"Тестовая организация",EmployeeSearch.Fold("Тестовая организация")),
                new(2,"Тестовый контрагент",EmployeeSearch.Fold("Тестовый контрагент")),new(3,"Тестовое физическое лицо",EmployeeSearch.Fold("Тестовое физическое лицо"))],
             InitialRecentPersons=[1,2]};
    }
}

/// <summary>Сообщения стенда для зафиксированного документа каталога без получения через выдуманный рабочий ключ.</summary>
/// <remarks>The work adapter is delegated unchanged. Catalog reads recheck the synthetic facts/preferences;
/// no read marks or real delivery occur. This is not proof of production receipt/substitution behavior.</remarks>
public sealed class SimulatedCatalogMessageReader(IMessageReader work,ICatalogReader catalog,ISearchResultsReader? search=null,ISharedFolderStore? shared=null) : IMessageReader
{
    /// <inheritdoc />
    public Task<MessagePage?> ReadAsync(WorkFolderKey folder,int documentId,PageRequest page,CancellationToken token)=>work.ReadAsync(folder,documentId,page,token);
    /// <inheritdoc />
    public async Task<MessagePage?> ReadInContextAsync(DocumentReadContext context,int documentId,PageRequest page,CancellationToken token)
    {
        if(context is WorkDocumentContext membership)return await work.ReadAsync(membership.Folder,documentId,page,token);
        var details=context switch
        {CatalogDocumentContext archive=>await catalog.ReadDetailsAsync(documentId,archive.Path,archive.Preferences,token),
         DocumentNodeContext node=>await ((IPinnedDocumentStore)catalog).ReadNodeDetailsAsync(node,documentId,token),
         SearchResultsContext results when search is not null=>await search.ReadDetailsAsync(results,documentId,token),
         SharedDocumentContext scope when shared is not null=>await shared.ReadDocumentAsync(scope.Folder,documentId,token),
         _=>throw new ArgumentException("Unknown read context.")};token.ThrowIfCancellationRequested();
        if(details is null)return null;
        return page.Offset>0?new([],false):new([new(documentId,"Тестовое сообщение каталога.",new(2026,10,1),2,"Тестовый получатель","Тестовый оператор",false)],false);
    }
}
