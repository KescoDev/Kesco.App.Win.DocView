using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class Ui59IncrementalSecondaryTests
{
    [Fact]
    public async Task FolderRefreshRetainsAlreadyLoadedExtentWithoutReadingTheWholeDirectory()
    {
        string directory=Path.Combine(Path.GetTempPath(),"DocView.B59.Extent."+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            for(int i=0;i<305;i++) await File.WriteAllBytesAsync(Path.Combine(directory,$"{i:000}.tif"),[0]);
            await using var folder=new LocalFolderSession(directory,new DirectoryIncomingFileSource(directory,IncomingFolderKind.SystemFolder,Guid.NewGuid()),action=>action(),()=>{});
            await folder.RefreshAsync(default); await folder.NextAsync(default); var rows=folder.Entries;
            Assert.Equal(200,rows.Count); Assert.True(folder.HasMore);
            await folder.RefreshAsync(default); Assert.Same(rows,folder.Entries); Assert.Equal(200,folder.Entries.Count);
            await folder.SortAsync(new(IncomingFileSortField.Name,true),default); Assert.Equal(100,folder.Entries.Count);
        }
        finally { Directory.Delete(directory,true); }
    }
    [Fact]
    public async Task LinkPopupAppendsStableLeavesAndDoesNotReadCollapsedGroups()
    {
        using var store = new SimulatedCatalogStore(Enumerable.Range(1,238).Select(id=>CatalogWorkflowTests.Doc(id)).ToArray(),
            [new(10,null,"Type")],CatalogWorkflowTests.Lookups(),new(1,CatalogGrouping.None))
        { LinkFacts = Enumerable.Range(2,237).Select(id=>new SimulatedDocumentLink(id,id,1)).ToArray() };
        await using var model = new DocumentLinkPopupViewModel(CatalogWorkflowTests.Browser(store),new DocumentNodeContext(1),1,new(1000,0));
        await model.LoadAsync(); var root = Assert.Single(model.Roots); var row = root.Children[0];
        root.IsExpanded = false; Assert.Null(model.IncrementalTarget); await model.LoadMoreAsync(); Assert.Equal(100,root.Children.Count);
        root.IsExpanded = true; await model.LoadMoreAsync(); await model.LoadMoreAsync();
        Assert.Equal(237,root.Children.Count); Assert.Same(row,root.Children[0]); Assert.Null(model.IncrementalTarget);
        Assert.Equal(237,root.Children.Select(node=>node.AutomationId).Distinct().Count());
    }
    [Fact]
    public async Task IncomingAppendKeepsSelectionAndNeverDispatchesImport()
    {
        string directory=Path.Combine(Path.GetTempPath(),"DocView.B59.Incoming."+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            for(int i=0;i<205;i++) await File.WriteAllBytesAsync(Path.Combine(directory,$"{i:000}.tif"),[0]);
            var source=new DirectoryIncomingFileSource(directory,IncomingFolderKind.SystemFolder,Guid.NewGuid());
            await using var delivery=new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
            await using var model=new AcquisitionViewModel(source,new(source,new NoImport(),delivery),1,AcquisitionMode.NewDocument,null);
            await model.RefreshAsync(); var row=model.Page!.Items[0]; model.Selected=[row];
            await model.LoadMoreAsync(); await model.LoadMoreAsync();
            Assert.Equal(205,model.Page.Items.Length); Assert.Null(model.Page.Continuation); Assert.Same(row,model.Page.Items[0]);
            Assert.Same(row,Assert.Single(model.Selected)); Assert.Null(model.CapturedImport);
            await model.SortAsync(new(IncomingFileSortField.Name,true)); Assert.Equal("000.tif",model.Page.Items[0].RelativeName); Assert.Empty(model.Selected);
        }
        finally { Directory.Delete(directory,true); }
    }
    private sealed class NoImport:IAcquisitionSaveConsumer
    {
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request,ImmutableArray<IIncomingFileRead> sources,CancellationToken token)=>throw new InvalidOperationException("Paging cannot import");
    }
}
