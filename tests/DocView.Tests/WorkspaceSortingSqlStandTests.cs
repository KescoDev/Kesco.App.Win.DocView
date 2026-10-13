using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture=DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>B02 whole authorized-set ordering on the unchanged SQL stand; all fixture writes roll back.</summary>
[Collection("SQL stand")]
public sealed class WorkspaceSortingSqlStandTests
{
    [SqlStandFact]
    public async Task WorkOrdersTheWholeSetWithStableNullDateTiesBeforeSmallPages()
    {
        await using var db=await Fixture.CreateAsync();var reader=new SqlArchiveReader(db);var workspace=await reader.GetWorkspaceAsync(default);
        var source=new WorkFolderKey(Assert.Single(workspace.Employees).Id);
        var baseline=(await reader.GetDocumentsAsync(source,new(0,200),default)).Items;
        foreach(var field in Enum.GetValues<DocumentSortField>())
        {
            var sort=new DocumentSort([new(field,true)]);
            var first=await reader.GetDocumentsAsync(source,new(0,67,sort),default);
            var second=await reader.GetDocumentsAsync(source,new(67,67,sort),default);
            var rows=first.Items.Concat(second.Items).ToArray();
            Assert.True(first.HasMore);Assert.False(second.HasMore);
            Assert.Equal(baseline.Select(x=>x.WorkItemId).Order(),rows.Select(x=>x.WorkItemId).Order());
            Assert.Equal(rows.Length,rows.Select(x=>x.WorkItemId).Distinct().Count());
            if(field==DocumentSortField.DocumentId)Assert.Equal(baseline.OrderBy(x=>x.DocumentId).ThenByDescending(x=>x.WorkItemId),rows);
            if(field==DocumentSortField.DocumentDate)Assert.Equal(baseline.OrderBy(x=>x.DocumentDate).ThenByDescending(x=>x.WorkItemId),rows);
            if(field==DocumentSortField.IsRead)Assert.Equal(baseline.OrderBy(x=>x.IsRead).ThenByDescending(x=>x.WorkItemId),rows);
        }
        var reverse=await reader.GetDocumentsAsync(source,new(0,67,DocumentSort.Default.Click(DocumentSortField.DocumentId)),default);
        Assert.Equal(baseline.Max(x=>x.DocumentId),reverse.Items[0].DocumentId);
        Assert.Empty((await reader.GetDocumentsAsync(new(999),new(sort:DocumentSort.Default.Click(DocumentSortField.Title)),default)).Items);
    }

    [SqlStandFact]
    public async Task CatalogAndFoundOrderingKeepExactlyTheAuthorizedMemberships()
    {
        await using var db=await Fixture.CreateAsync();var catalog=new SqlCatalogStore(db);
        await db.ExecuteAsync("""
            INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (11, 'DV-order-fixture');
            INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (11, 1);
            """);
        var prefs=new CatalogPreferences(null,CatalogGrouping.None);
        Assert.Equal(CatalogWriteOutcome.Completed,(await catalog.SavePreferencesAsync(prefs,null,default)).Outcome);
        var baseline=(await catalog.ReadDocumentsAsync(CatalogPath.Root,prefs,new(0,200),default)).Items;
        Assert.DoesNotContain(baseline,x=>x.DocumentId is 139 or 140);
        var found=new SqlFoundSearchStore(db);await found.SearchAsync(new(Enumerable.Range(1,140).ToArray(),FoundSearchMode.Replace),default);
        var search=new SqlSearchResultsReader(db);var context=new FoundDocumentContext(1);
        var foundBaseline=(await search.ReadDocumentsAsync(context,new(0,200),default)).Items;
        foreach(var field in Enum.GetValues<DocumentSortField>().Where(x=>x!=DocumentSortField.MessageAt))
        {
            var sort=new DocumentSort([new(field,true)]);
            var rows=(await catalog.ReadDocumentsAsync(CatalogPath.Root,prefs,new(0,67,sort),default)).Items
                .Concat((await catalog.ReadDocumentsAsync(CatalogPath.Root,prefs,new(67,67,sort),default)).Items)
                .Concat((await catalog.ReadDocumentsAsync(CatalogPath.Root,prefs,new(134,67,sort),default)).Items).ToArray();
            Assert.Equal(baseline.Select(x=>x.DocumentId).Order(),rows.Select(x=>x.DocumentId).Order());
            var results=(await search.ReadDocumentsAsync(context,new(0,67,sort),default)).Items
                .Concat((await search.ReadDocumentsAsync(context,new(67,67,sort),default)).Items)
                .Concat((await search.ReadDocumentsAsync(context,new(134,67,sort),default)).Items).ToArray();
            Assert.Equal(foundBaseline.Select(x=>x.DocumentId).Order(),results.Select(x=>x.DocumentId).Order());
            if(field==DocumentSortField.DocumentDate)
            {Assert.Equal(baseline.OrderBy(x=>x.DocumentDate).ThenBy(x=>x.DocumentId),rows);Assert.Equal(foundBaseline.OrderBy(x=>x.DocumentDate).ThenBy(x=>x.DocumentId),results);}
            if(field==DocumentSortField.DocumentId)
            {Assert.Equal(baseline.OrderBy(x=>x.DocumentId),rows);Assert.Equal(foundBaseline.OrderBy(x=>x.DocumentId),results);}
        }
    }
}
