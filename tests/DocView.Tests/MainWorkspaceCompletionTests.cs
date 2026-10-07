using DocView.Application;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Portable admission and viewport regressions for the completed shared workspace composition.</summary>
public sealed class MainWorkspaceCompletionTests
{
    [Fact]
    public void MinimumViewportFitsAllMessagePlacementsAndRestoresIndependentManualIntent()
    {
        var manual = new WorkspaceLayoutPreference(TreeHeight: 228, ListMessageHeight: 144, SideMessageWidth: 270, BottomMessageHeight: 190);
        foreach (int placement in new[] { 0, 1, 2 })
        {
            var preference = manual with { MessagePlacement = placement };
            var small = WorkspaceViewportLayout.Fit(preference, 704, 290);
            Assert.InRange(small.TreeHeight + small.ListMessageHeight + (placement == 0 ? 16 : 8) + 80, 0, 290);
            if (placement == 1) Assert.True(small.SideMessageWidth + 216 <= 704);
            if (placement == 2) Assert.True(small.BottomMessageHeight + 168 <= 290);
            var restored = WorkspaceViewportLayout.Fit(preference, 2560, 1270);
            Assert.Equal(manual.TreeHeight, restored.TreeHeight);
            if (placement == 0) Assert.Equal(manual.ListMessageHeight, restored.ListMessageHeight);
            if (placement == 1) Assert.Equal(manual.SideMessageWidth, restored.SideMessageWidth);
            if (placement == 2) Assert.Equal(manual.BottomMessageHeight, restored.BottomMessageHeight);
            Assert.Equal(228, preference.TreeHeight);
        }
    }

    [Fact]
    public void HiddenMessagesReleaseAllTracksWithoutOverwritingManualDimensions()
    {
        var preference = new WorkspaceLayoutPreference(MessagesVisible: false, TreeHeight: 1900,
            ListMessageHeight: 1800, SideMessageWidth: 2900, BottomMessageHeight: 1900);
        var fitted = WorkspaceViewportLayout.Fit(preference, 704, 290);
        Assert.Equal(0, fitted.ListMessageHeight);
        Assert.Equal(0, fitted.SideMessageWidth);
        Assert.Equal(0, fitted.BottomMessageHeight);
        Assert.True(fitted.TreeHeight + 88 <= 290);
        Assert.Equal(1900, preference.TreeHeight);
        Assert.Equal(1900, preference.BottomMessageHeight);
    }

    [Fact]
    public async Task StartupAdmissionRejectsActionsAndRestoresOwnerOnlyCapabilitiesAfterCompletion()
    {
        var store = new SimulatedArchiveReader();
        var delegated = new SimulatedSubstitutionArchive(store);
        using var catalogStore = CatalogWorkflowTests.Store();
        await using var archive = new ArchiveViewModel(new(delegated, NullLogger<ArchiveBrowser>.Instance));
        await using var workspace = new ArchiveWorkspaceViewModel(archive, new(CatalogWorkflowTests.Browser(catalogStore)));
        await using var folders = new FolderViewModel(archive, new(store, NullLogger<FolderRenamer>.Instance), new(store, NullLogger<FolderCreator>.Instance));
        await using var shell = new ArchiveShellViewModel(workspace, archive, folders, null, new(true, true, true, true, true, true, true, true), NullLogger.Instance);
        int writes = 0;
        var create = shell.Register("Archive.CreateFolder", () => { writes++; return Task.CompletedTask; });
        await archive.RefreshAsync();
        shell.UpdateViewState(new(Initializing: true));
        Assert.False(shell.CanCreateFolder);
        Assert.False(shell.CanOpenSearch);
        Assert.False(shell.CanUseSharedCommands);
        Assert.False(shell.CanUseHistory);
        Assert.False(shell.CanExecute("Archive.Refresh"));
        Assert.False(shell.CanExecute("Menu.NewWindow"));
        await create.ExecuteAsync();
        Assert.Equal(0, writes);
        shell.UpdateViewState(new());
        Assert.True(create.CanExecute(null));
        Assert.True(shell.CanOpenSearch);
        await workspace.SelectAsync(archive.Folders.Single(x => x.Key.EmployeeId == 2));
        Assert.False(create.CanExecute(null));
        Assert.False(shell.CanOpenOwnerSharedAccess);
        await create.ExecuteAsync();
        Assert.Equal(0, writes);
    }

    [Fact]
    public async Task NewWindowCommandRequiresCurrentCardAndRejectsDialogAndClearedSelection()
    {
        var store = new SimulatedArchiveReader();
        using var catalogStore = CatalogWorkflowTests.Store();
        await using var archive = new ArchiveViewModel(new(store, NullLogger<ArchiveBrowser>.Instance));
        await using var workspace = new ArchiveWorkspaceViewModel(archive, new(CatalogWorkflowTests.Browser(catalogStore)));
        await using var folders = new FolderViewModel(archive, new(store, NullLogger<FolderRenamer>.Instance), new(store, NullLogger<FolderCreator>.Instance));
        await using var shell = new ArchiveShellViewModel(workspace, archive, folders, null, new(true, true, true, true, true, true, true, true), NullLogger.Instance);
        int opens = 0;
        var command = shell.Register("Menu.NewWindow", () => { opens++; return Task.CompletedTask; });
        await archive.RefreshAsync();
        await command.ExecuteAsync();
        Assert.Equal(0, opens);
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]);
        Assert.NotNull(workspace.Details);
        Assert.NotNull(workspace.ReadContext);
        Assert.True(command.CanExecute(null));
        shell.UpdateViewState(new(WorkDialogOpen: true));
        await command.ExecuteAsync();
        Assert.Equal(0, opens);
        shell.UpdateViewState(new());
        await command.ExecuteAsync();
        Assert.Equal(1, opens);
        await workspace.ClearSelectionAsync();
        await command.ExecuteAsync();
        Assert.Equal(1, opens);
        Assert.False(command.CanExecute(null));
    }

    [Fact]
    public async Task ThumbnailVisibilityIsWindowLocalAndDoesNotDecodeOrChangePageState()
    {
        var fixture = new DocumentViewerContentTests.Fixture();
        await using var first = new PreviewViewModel(fixture.Catalog);
        await using var second = new PreviewViewModel(fixture.Catalog);
        await first.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        await first.NextCommand.ExecuteAsync();
        await first.RotateCommand.ExecuteAsync();
        var frame = first.Frame;
        int renders = fixture.Render.Requests.Count;
        await first.ToggleThumbnailsCommand.ExecuteAsync();
        Assert.False(first.ThumbnailsVisible);
        Assert.True(second.ThumbnailsVisible);
        Assert.Same(frame, first.Frame);
        Assert.Equal(1, first.PageIndex);
        Assert.Equal(renders, fixture.Render.Requests.Count);
        await first.ToggleThumbnailsCommand.ExecuteAsync();
        Assert.True(first.ThumbnailsVisible);
        Assert.Same(frame, first.Frame);
        Assert.Equal(renders, fixture.Render.Requests.Count);
        await first.DisposeAsync();
        Assert.False(first.ToggleThumbnailsCommand.CanExecute(null));
    }

    [Fact]
    public async Task PendingImageLoadCannotToggleThumbnailsOrPublishAnExtraRender()
    {
        var fixture = new DocumentViewerContentTests.Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Render.BeforeReturn = _ => { entered.TrySetResult(); return release.Task; };
        await using var preview = new PreviewViewModel(fixture.Catalog);
        var loading = preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        try
        {
            Assert.False(preview.ToggleThumbnailsCommand.CanExecute(null));
            await preview.ToggleThumbnailsCommand.ExecuteAsync();
            Assert.True(preview.ThumbnailsVisible);
            Assert.Single(fixture.Render.Requests);
        }
        finally { release.TrySetResult(); await loading; }
        Assert.True(preview.ToggleThumbnailsCommand.CanExecute(null));
    }
}
