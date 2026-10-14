using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class Ui59ScannerRootsTests
{
    [Fact]
    public async Task IndependentRootsRemainVisibleAndTreeRefreshRetainsSelectedFolderFiles()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work,new(CatalogWorkflowTests.Browser(catalog)));
        workspace.ConfigureExternalNavigation([new(LegacyWorkspaceContext.Scaner,"Сканер","External.Scaner"),
            new(LegacyWorkspaceContext.SystemFolder,"Папка на диске…","External.SystemFolder")]);
        string a = Path.Combine(Path.GetTempPath(),"B59.rootA"), b = Path.Combine(Path.GetTempPath(),"B59.rootB"), child = Path.Combine(a,"child");
        workspace.ConfigureScannerRoots([a,b]);
        var tree = new ExternalDirectoryTreeSnapshot(a,[new(a,[],[child]) { FilesLoaded=false },new(child,[],[]) { FilesLoaded=false }],[]);
        var first = workspace.InstallScannerTree(tree);
        workspace.InstallScannerTree(new(b,[],[b]));
        var roots = workspace.Folders.OfType<ExternalNavigationNode>().Where(node=>node.Kind==LegacyWorkspaceContext.Scaner).ToArray();
        Assert.Equal(2,roots.Length); Assert.True(roots[0].Complete); Assert.False(roots[1].Complete);
        Assert.Same(first,roots[0].DirectoryNode); Assert.Equal(child,Assert.Single(roots[0].Children).FullPath);
        Assert.Equal(b,roots[1].DirectoryNode!.FullPath); Assert.Contains(Path.GetFileName(a),roots[0].Caption); Assert.Contains(Path.GetFileName(b),roots[1].Caption);
        Assert.DoesNotContain(Path.GetTempPath(), roots[0].Caption);
        var file = new IncomingFile(Guid.Empty,"one.tif",1,DateTime.UtcNow,DateTime.UtcNow,DateTime.UtcNow,"one","1");
        workspace.ShowExternalDirectory(a,[new(Path.Combine(a,file.RelativeName),false) { File=file }]);
        var row=Assert.Single(first.Files);
        workspace.InstallScannerTree(tree);
        Assert.Same(row,Assert.Single(first.Files)); Assert.True(first.IsSelected);
        Assert.Equal(child,Assert.Single(first.Children).FullPath);
        Assert.DoesNotContain(workspace.Folders.OfType<LocalFileNavigationNode>(),node=>node.FullPath==a || node.FullPath==b);
        workspace.ConfigureScannerRoots([a]);
        var retained = Assert.Single(workspace.Folders.OfType<ExternalNavigationNode>().Where(node=>node.Kind==LegacyWorkspaceContext.Scaner));
        Assert.Same(roots[0],retained); Assert.Equal("Сканер",retained.Caption);
        Assert.Same(row,Assert.Single(retained.DirectoryNode!.Files));
    }
}
