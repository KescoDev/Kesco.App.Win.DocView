using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Постоянные условия SQL 2008 R2 для чтения из общей таблицы; значения параметров не становятся идентификаторами SQL.</summary>
internal static class DocumentReadSql
{
    /// <summary>Возвращает начальную часть и условие для псевдонима d; вызывающая сторона добавляет собственный параметризованный идентификатор документа.</summary>
    internal static (string Prelude,string Predicate) For(DocumentReadContext context,Dictionary<string,object?> values)
    {
        switch(context)
        {
            case SharedDocumentContext shared:
                values["SharedOwner"]=shared.Folder.OwnerId;values["SharedFolder"]=shared.Folder.FolderId;
                return(SharedFolderSql.Actor(false),SharedFolderSql.MembershipFilter);
            case WorkDocumentContext work:
                values["Employee"]=work.Folder.EmployeeId;values["Folder"]=work.Folder.FolderId;
                return("","""
                    EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе work WHERE work.КодДокумента=d.КодДокумента
                      AND work.КодСотрудника=@Employee AND ((@Folder IS NULL AND work.КодПапкиДокументов IS NULL) OR work.КодПапкиДокументов=@Folder))
                    """);
            case CatalogDocumentContext catalog:
                if(!catalog.Preferences.Accepts(catalog.Path))throw new ArgumentException("Invalid catalog context.");
                foreach(var entry in CatalogSql.Parameters(catalog.Path,catalog.Preferences))values[entry.Key]=entry.Value;
                return(CatalogSql.ReadGuard+CatalogSql.Dates,CatalogSql.DocumentFilter);
            case DocumentNodeContext node:
                DocumentNodeSql.Parameters(node,values);return("",DocumentNodeSql.Filter);
            case SearchResultsContext search:
                return SearchResultsSql.For(search,values);
            default:throw new ArgumentException("Unknown document read context.");
        }
    }
}
