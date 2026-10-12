using DocView.Application;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ExternalFileWorkspaceTests
{
    [Fact]
    public async Task FilePathSelectionHasNoArchiveAuthorityAndSurvivesRefresh()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(CatalogWorkflowTests.Browser(catalog)));
        await work.RefreshAsync(); await workspace.SelectDocumentsAsync([workspace.Documents[0]]);
        Assert.NotNull(workspace.ReadContext);
        string path = Path.Combine(Path.GetTempPath(), "DocView.External", "one.tif");
        var leaf = workspace.ShowExternalFile(path);
        Assert.True(workspace.IsExternalFile); Assert.False(workspace.IsWork);
        Assert.Null(workspace.ReadContext); Assert.Null(workspace.Details); Assert.Empty(workspace.Documents);
        Assert.False(work.SelectedFolder!.IsSelected); Assert.Empty(work.SelectedWorkItemIds);
        var root = Assert.Single(workspace.Folders.OfType<LocalFileNavigationNode>());
        Assert.Equal(Path.GetDirectoryName(path), root.Caption); Assert.Same(leaf, Assert.Single(root.Children));
        Assert.True(leaf.IsSelected); Assert.Equal("one.tif", leaf.Caption);
        Assert.Same(leaf, workspace.ShowExternalFile(path));
        await workspace.RefreshAsync(); Assert.True(workspace.IsExternalFile); Assert.True(leaf.IsSelected);
        await workspace.SelectAsync(work.Folders[0]);
        Assert.True(workspace.IsWork); Assert.NotNull(workspace.ReadContext);
        Assert.Same(root, Assert.Single(workspace.Folders.OfType<LocalFileNavigationNode>()));
    }

    [Fact]
    public async Task ConnectedSharedFoldersRemainAbsentFromTreeProjection()
    {
        var archive = new SimulatedArchiveReader();
        await using var work = new ArchiveViewModel(new(archive, NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        var sharedStore = new SimulatedSharedFolderStore(archive);
        var shared = new SharedFoldersViewModel(new(sharedStore, sharedStore, NullLogger<SharedFolderService>.Instance));
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(CatalogWorkflowTests.Browser(catalog)), shared: shared);
        await work.RefreshAsync(); await shared.RefreshAsync();
        Assert.NotEmpty(shared.Roots);
        Assert.DoesNotContain(workspace.Folders, n => shared.Roots.Contains(n));
        Assert.NotEmpty(workspace.Folders.OfType<FolderNode>());
        workspace.ShowExternalFile(Path.Combine(Path.GetTempPath(), "proof.tif"));
        Assert.DoesNotContain(workspace.Folders, n => shared.Roots.Contains(n));
    }

    [Fact]
    public async Task CapacityIsCheckedBeforeChangingCurrentSelectionAndDuplicatesReuseIdentity()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(CatalogWorkflowTests.Browser(catalog)));
        string directory = Path.Combine(Path.GetTempPath(), "DocView.External");
        LocalFileNavigationNode? last = null;
        for (int i = 0; i < 32; i++) last = workspace.ShowExternalFile(Path.Combine(directory, $"{i}.tif"));
        Assert.Throws<InvalidOperationException>(() => workspace.ValidateExternalFileNavigation(Path.Combine(directory, "overflow.tif")));
        Assert.True(last!.IsSelected); Assert.Equal(32, workspace.ExternalFilesInDirectory(last.FullPath).Count);
        Assert.Same(last, workspace.ShowExternalFile(last.FullPath));
    }
}
