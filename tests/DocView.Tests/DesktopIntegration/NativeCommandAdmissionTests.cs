using DocView.Application;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DesktopIntegration;

public sealed class NativeCommandAdmissionTests
{
    [Fact]
    public async Task ExactSelectionAndOwnedOperationAdmissionPreventsConflictingDispatch()
    {
        var store = new SimulatedArchiveReader(); using var catalogStore = CatalogWorkflowTests.Store();
        await using var archive = new ArchiveViewModel(new(store, NullLogger<ArchiveBrowser>.Instance));
        await using var workspace = new ArchiveWorkspaceViewModel(archive, new(CatalogWorkflowTests.Browser(catalogStore)));
        await using var folders = new FolderViewModel(archive, new(store, NullLogger<FolderRenamer>.Instance), new(store, NullLogger<FolderCreator>.Instance));
        await using var shell = new ArchiveShellViewModel(workspace, archive, folders, null,
            new(true, true, true, true, true, true, true, NativeArchiveMutation: true, NativeRecovery: true), NullLogger.Instance);
        int dispatch = 0; var delete = shell.Register("Menu.NativeDocumentDelete", () => { dispatch++; return Task.CompletedTask; });
        await archive.RefreshAsync(); Assert.False(delete.CanExecute(null));
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]); Assert.True(delete.CanExecute(null));
        Assert.False(shell.CanExecute("Menu.NativeMerge"));
        shell.UpdateViewState(new(NativeOperationOpen: true)); await delete.ExecuteAsync();
        Assert.Equal(0, dispatch); Assert.False(shell.CanExecute("Menu.NativeExactRecovery"));
        shell.UpdateViewState(new()); await delete.ExecuteAsync(); Assert.Equal(1, dispatch);
        await workspace.SelectDocumentsAsync(workspace.Documents.Take(2).ToArray());
        Assert.False(delete.CanExecute(null)); Assert.True(shell.CanExecute("Menu.NativeMerge"));
        shell.UpdateViewState(new(Closing: true)); Assert.False(shell.CanExecute("Menu.NativeMerge"));
    }
}
