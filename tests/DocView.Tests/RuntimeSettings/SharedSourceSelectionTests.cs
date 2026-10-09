using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.RuntimeSettings;

public sealed class SharedSourceSelectionTests
{
    [Fact]
    public async Task InactiveSharedRefreshRetainsReadSnapshotWithoutReactivatingTreeOrStealingWorkContext()
    {
        var own=new SimulatedArchiveReader();var store=new SimulatedSharedFolderStore(own);
        await using var work=new ArchiveViewModel(new(own,NullLogger<ArchiveBrowser>.Instance));
        using var catalog=CatalogWorkflowTests.Store();
        var shared=new SharedFoldersViewModel(new(store,store,NullLogger<SharedFolderService>.Instance));
        await using var workspace=new ArchiveWorkspaceViewModel(work,new(CatalogWorkflowTests.Browser(catalog)),shared:shared);
        await work.RefreshAsync();await shared.ExpandAsync();
        await workspace.SelectAsync(shared.Root.Children.Single(x=>x.Folder?.Key.FolderId==301));
        Assert.True(shared.Root.Children.Single(x=>x.Folder?.Key.FolderId==301).IsSelected);
        var key=shared.Selected!.Key;int count=shared.Documents.Count;
        await workspace.SelectAsync(work.Folders.Single(x=>x.Key==new WorkFolderKey(1)));
        await shared.RefreshAsync();
        Assert.True(workspace.IsWork);Assert.Equal(new WorkDocumentContext(new(1)),workspace.ReadContext);
        Assert.Equal(key,shared.Selected!.Key);Assert.Equal(count,shared.Documents.Count);
        Assert.All(shared.Root.Children.SelectMany(x=>x.Children.Prepend(x)),node=>Assert.False(node.IsSelected));
        await workspace.SelectAsync(shared.Root.Children.Single(x=>x.Folder?.Key==key));
        Assert.True(workspace.IsShared);Assert.True(shared.Root.Children.Single(x=>x.Folder?.Key==key).IsSelected);
    }
}
