using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.RuntimeSettings;

public sealed class WorkspaceLoadOrderTests
{
    [Theory]
    [MemberData(nameof(Selections))]
    public async Task ActualWorkspaceOrdersPhasesAndCancelledSelectionNeverStartsItsSecondPhase(string source,bool messagesFirst,bool cancel)
    {
        var content=new DocumentViewerContentTests.Fixture();var calls=new List<string>();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Phase(string name)
        {calls.Add(name);if(calls.Count==1){entered.TrySetResult();await release.Task;}}
        content.Render.BeforeReturn=_=>Phase("image");
        var messageReader=new Messages(()=>Phase("messages"));
        await using var preview=new PreviewViewModel(content.Catalog);preview.ApplyLoadPreferences(new(){LoadMessagesFirst=messagesFirst});
        await using var messages=new MessageViewModel(new(messageReader,NullLogger<MessageBrowser>.Instance));
        var own=new SimulatedArchiveReader();
        await using var work=new ArchiveViewModel(new(own,NullLogger<ArchiveBrowser>.Instance),preview,messages);
        using var catalog=new SimulatedCatalogStore([CatalogWorkflowTests.Doc(1),CatalogWorkflowTests.Doc(2)],
            [new(10,null,"Type")],CatalogWorkflowTests.Lookups(),new(1),pinnedDocuments:"1"){Links=[(1,2)]};
        content.Store.Set(new(2,20,true,[DocumentViewerContentTests.Image(20,2)]));
        var found=new SimulatedFoundSearchStore([new FoundDocument(1,"One","","",null){MainImageId=10}]);
        await found.SearchAsync(new([1],FoundSearchMode.Replace),default);
        var reader=new SimulatedSearchResultsReader(found,new Dictionary<int,ISavedQueryStore>(),[DocumentViewerContentTests.Details()]);
        var search=new SearchResultsViewModel(new(reader,NullLogger<SearchResultsBrowser>.Instance),new SearchXmlAnalyzer(new LegacySearchXmlAdapter()));
        var sharedStore=new SimulatedSharedFolderStore(own);
        var shared=new SharedFoldersViewModel(new(sharedStore,sharedStore,NullLogger<SharedFolderService>.Instance));
        await using var workspace=new ArchiveWorkspaceViewModel(work,new(CatalogWorkflowTests.Browser(catalog)),search,shared:shared);
        await work.RefreshAsync();
        if(source is "Work" or "Shared")content.Store.Set(new(1001,10,true,[DocumentViewerContentTests.Image(10,1001)]));
        switch(source)
        {
            case "Catalog": await workspace.GoToCatalogPathAsync(CatalogPath.Parse("|\\L:2\\T:10"),default);break;
            case "Found": await workspace.ShowFoundAsync(1);break;
            case "Shared": await shared.ExpandAsync();await workspace.SelectAsync(shared.Root.Children.Single(x=>x.Folder?.Key.FolderId==301));break;
            case "DocumentNode": await workspace.Catalog.LoadPinnedAsync();await workspace.SelectAsync(workspace.Catalog.PinnedNodes.Single());break;
            case "Work": break;
            default: throw new ArgumentOutOfRangeException(nameof(source));
        }
        var select=workspace.SelectDocumentsAsync([workspace.Documents.First()]);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));Assert.Equal(messagesFirst?"messages":"image",Assert.Single(calls));Assert.False(select.IsCompleted);
            if(cancel)await workspace.ClearSelectionAsync();
        }
        finally{release.TrySetResult();await select;}
        Assert.Equal(cancel?1:2,calls.Count);
        if(!cancel)Assert.Equal(messagesFirst?new[]{"messages","image"}:new[]{"image","messages"},calls);
        else{Assert.Null(preview.Frame);Assert.Empty(messages.Items);}
    }
    public static IEnumerable<object[]> Selections()=>
        from source in new[]{"Work","Catalog","Found","Shared","DocumentNode"}
        from messagesFirst in new[]{false,true}
        from cancel in new[]{false,true}
        select new object[]{source,messagesFirst,cancel};
    private sealed class Messages(Func<Task> read):IMessageReader
    {
        public Task<MessagePage?> ReadAsync(WorkFolderKey folder,int id,PageRequest page,CancellationToken token)=>ReadInContextAsync(new WorkDocumentContext(folder),id,page,token);
        public async Task<MessagePage?> ReadInContextAsync(DocumentReadContext context,int id,PageRequest page,CancellationToken token)
        {await read();return new([],false);}
    }
}
