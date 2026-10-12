using DocView.Application;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ExternalFileWorkspaceTests
{
    [Fact]
    public async Task DisconnectRootRemovesOnlyNavigationAndPreservesOtherConnectedDirectory()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(CatalogWorkflowTests.Browser(catalog)));
        var first = workspace.ShowExternalDirectory(Path.Combine(Path.GetTempPath(), "DocView.Detach", "one"), []);
        var second = workspace.ShowExternalDirectory(Path.Combine(Path.GetTempPath(), "DocView.Detach", "two"), []);
        workspace.DisconnectExternalDirectory(first);
        Assert.Same(second, Assert.Single(workspace.Folders.OfType<LocalFileNavigationNode>())); Assert.True(workspace.IsExternalFile);
        workspace.ClearExternalFileSelection(); // Main has already drained the editor before detach.
        workspace.DisconnectExternalDirectory(second);
        Assert.Empty(workspace.Folders.OfType<LocalFileNavigationNode>()); Assert.False(workspace.IsExternalFile);
        workspace.DisconnectExternalDirectory(second); // A stale command is harmless.
    }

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
        Assert.Equal(Path.GetDirectoryName(path), root.Caption); Assert.Empty(root.Children); Assert.Same(leaf, Assert.Single(root.Files));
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
    public async Task NestedFolderReconciliationPreservesDirectoryAndSelectedFileIdentityWithoutFileTreeLeaves()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(CatalogWorkflowTests.Browser(catalog)));
        string directory = Path.Combine(Path.GetTempPath(), "DocView.External"), nested = Path.Combine(directory, "вложенная");
        var child = new LocalFileNavigationNode(nested, true);
        var root = workspace.ShowExternalDirectory(directory, [child, new(Path.Combine(directory, "same.tif"), false)]);
        Assert.Same(child, Assert.Single(root.Children)); Assert.Equal("вложенная", child.Caption);
        string file = Path.Combine(nested, "same.tif");
        Assert.Same(child, workspace.ShowExternalDirectory(nested, [new(file, false)]));
        var selected = workspace.ShowExternalFile(file);
        workspace.ShowExternalDirectory(nested, [new(file, false)]);
        Assert.Same(selected, Assert.Single(child.Files)); Assert.True(selected.IsSelected);
        Assert.Empty(child.Children); Assert.Same(root, Assert.Single(workspace.Folders.OfType<LocalFileNavigationNode>()));
        Assert.Null(workspace.ReadContext); Assert.Empty(workspace.Documents);
    }
    [Fact]
    public async Task DirectoryListingIsNotLimitedTo32ExplicitFilesAndDuplicatesReuseIdentity()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(CatalogWorkflowTests.Browser(catalog)));
        string directory = Path.Combine(Path.GetTempPath(), "DocView.External");
        LocalFileNavigationNode? last = null;
        for (int i = 0; i < 100; i++) last = workspace.ShowExternalFile(Path.Combine(directory, $"{i}.tif"));
        workspace.ValidateExternalFileNavigation(Path.Combine(directory, "next.tif"));
        Assert.True(last!.IsSelected); Assert.Equal(100, workspace.ExternalFilesInDirectory(last.FullPath).Count);
        Assert.Same(last, workspace.ShowExternalFile(last.FullPath));
    }
}
