using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class Ui59IncrementalArchiveTests
{
    [Fact]
    public async Task WorkAppendRetainsCommonGridIdentityCardAndSelection()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(),NullLogger<ArchiveBrowser>.Instance));
        using var store = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work,new(CatalogWorkflowTests.Browser(store)));
        await work.RefreshAsync();
        Assert.Equal(100,workspace.Documents.Count);
        var row = workspace.Documents[20]; await workspace.SelectDocumentsAsync([row]);
        var details = workspace.Details;
        await workspace.LoadMoreAsync();
        Assert.Equal(125,workspace.Documents.Count); Assert.False(workspace.HasMore);
        Assert.Same(row,workspace.Documents[20]); Assert.Same(details,workspace.Details);
        Assert.Same(row,Assert.Single(workspace.VisibleSelection));
        await workspace.LoadMoreAsync(); Assert.Equal(125,workspace.Documents.Count);
    }
    [Fact]
    public async Task CatalogAppendsThreePagesAndRetainsFirstRowAndCard()
    {
        using var store = CatalogWorkflowTests.Store(docs:Enumerable.Range(1,237).Select(id=>CatalogWorkflowTests.Doc(id)).ToArray());
        await using var model = new CatalogViewModel(CatalogWorkflowTests.Browser(store));
        await model.RefreshAsync(); await model.NavigateAsync(CatalogPath.Parse("|\\L:2\\T:10"));
        Assert.Equal(100,model.Documents.Count);
        var row = model.Documents[0]; await model.SelectDocumentAsync(row.DocumentId); var card = model.Details;
        await model.LoadMoreAsync(); await model.LoadMoreAsync(); await model.LoadMoreAsync();
        Assert.Equal(237,model.Documents.Count); Assert.Same(row,model.Documents[0]); Assert.Same(card,model.Details);
        Assert.False(model.HasMore); Assert.Equal(237,model.Documents.Select(x=>x.DocumentId).Distinct().Count());
    }
    [Fact]
    public async Task FoundAppendsPersistedResultWithoutRepeatingSearch()
    {
        var store = new SimulatedFoundSearchStore(Enumerable.Range(1,237).Select(id=>new FoundDocument(id,"test","type","",null)));
        await using var model = new FoundSearchViewModel(new(store,NullLogger<FoundSearchService>.Instance));
        await model.SearchAsync(string.Join(',',Enumerable.Range(1,237)),FoundSearchMode.Replace);
        var receipt = model.Receipt; var row = model.Items[0];
        await model.LoadMoreAsync(); await model.LoadMoreAsync();
        Assert.Equal(237,model.Items.Count); Assert.Same(row,model.Items[0]); Assert.Same(receipt,model.Receipt);
        Assert.False(model.HasMore);
    }
}
