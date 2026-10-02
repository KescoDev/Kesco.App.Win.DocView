using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class SubstitutionTests
{
    [Fact]
    public async Task TreeSeparatesWorkPermissionFromFolderAdministration()
    {
        var sim = new SimulatedSubstitutionArchive(new());
        await using var model = new ArchiveViewModel(Browser(sim));
        await model.RefreshAsync();
        var own = model.Folders.Single(x => x.Key.EmployeeId == 1);
        var other = model.Folders.Single(x => x.Key.EmployeeId == 2);
        Assert.True(own.CanCreate); Assert.True(own.CanManageWork);
        Assert.True(other.CanManageWork); Assert.False(other.CanCreate);
        Assert.All(other.Children, x => { Assert.True(x.CanManageWork); Assert.False(x.CanRename); Assert.False(x.CanDelete); });
        sim.Granted = false; await model.RefreshAsync();
        Assert.DoesNotContain(model.Folders, x => x.Key.EmployeeId == 2);
    }

    [Fact]
    public async Task CapturedSubstituteCanAddButCannotCreateFolderOrChangeOwnPlacements()
    {
        var own = new SimulatedArchiveReader(); var sim = new SimulatedSubstitutionArchive(own);
        await using var controller = new DocumentWorkViewModel(2, new(sim, NullLogger<DocumentWorkService>.Instance), Browser(sim), Creator(own));
        await controller.LoadAsync("2001"); Assert.True(controller.CanAddTo(new(2, 1011)));
        Assert.False(controller.CanManageFolders);
        Assert.Throws<InvalidOperationException>(() => controller.BeginCreateFolder(new(2)));
        await controller.AddAsync(new(2, 1011));
        Assert.Equal(new(2, 1011), Assert.Single(controller.State!.Placements).Folder);
        Assert.Empty((await sim.ReadAsync(2001, 1, default))!.Placements);
    }

    [Fact]
    public async Task BatchAndHistoryRetainEmployeeAndRestoreAllPlacements()
    {
        var own = new SimulatedArchiveReader(); var sim = new SimulatedSubstitutionArchive(own);
        var service = Service(sim); await using var history = new WorkHistoryViewModel(new WorkHistory(service));
        await using var controller = new WorkBatchViewModel(2, [1001], true, service, Browser(sim), Creator(own), history);
        await controller.LoadAsync(); Assert.True(controller.CanApply); Assert.False(controller.CanManageFolders);
        controller.ReadMessages = true; await controller.ApplyAsync();
        Assert.Equal((0, 2, 1), (controller.Receipt!.Added, controller.Receipt.Removed, controller.Receipt.ReadDocuments));
        Assert.Equal(2, (await sim.ReadAsync(1001, 1, default))!.Placements.Count);
        await history.ReplayAsync(false);
        Assert.Equal(new[] { new WorkFolderKey(2), new WorkFolderKey(2, 1010) }, (await sim.ReadAsync(1001, 2, default))!.Placements.Select(p => p.Folder));
        Assert.Empty((await sim.ReadBatchAsync(2, [1001], default))!.UnreadDocumentIds);
    }

    [Fact]
    public async Task RevokedLoadedDialogAndHistoryCannotUseStaleGrant()
    {
        var own = new SimulatedArchiveReader(); var sim = new SimulatedSubstitutionArchive(own);
        var service = Service(sim); var history = new WorkHistory(service);
        history.RecordAdded((await sim.AddAsync(2001, new(2), default))!);
        await using var controller = new WorkBatchViewModel(2, [1001], false, service, Browser(sim), Creator(own));
        await controller.LoadAsync(); controller.Folders.Single(x => x.Key.FolderId == 1011).Present = true;
        Assert.Throws<InvalidOperationException>(() => controller.BeginCreateFolder(new(2, 1011)));
        sim.Granted = false; await controller.ApplyAsync(); Assert.Null(controller.Receipt); Assert.True(controller.RequiresRefresh);
        Assert.Equal(0, await history.ReplayAsync(false, 1, default)); Assert.Single(history.Undo);
        await controller.LoadAsync(); Assert.Null(controller.Snapshot); Assert.False(controller.CanApply);
        sim.Granted = true;
        Assert.DoesNotContain((await sim.ReadAsync(1001, 2, default))!.Placements, x => x.Folder.FolderId == 1011);
        Assert.Single((await sim.ReadAsync(2001, 2, default))!.Placements);
    }

    [Fact]
    public async Task RevokedSingleAddAndForeignContextDoNotDiscloseOrWrite()
    {
        var own = new SimulatedArchiveReader(); var sim = new SimulatedSubstitutionArchive(own);
        await using var controller = new DocumentWorkViewModel(2, new(sim, NullLogger<DocumentWorkService>.Instance), Browser(sim), Creator(own));
        await controller.LoadAsync("2001"); sim.Granted = false; await controller.AddAsync(new(2));
        Assert.Null(controller.Receipt); Assert.True(controller.RequiresRefresh);
        await controller.LoadAsync("2001"); Assert.Empty(controller.Destinations); Assert.Null(controller.State);
        Assert.Null(await sim.ReadBatchAsync(3, [1001], default));
        Assert.Empty((await sim.GetDocumentsAsync(new(3), new(), default)).Items);
        sim.Granted = true; Assert.Empty((await sim.ReadAsync(2001, 2, default))!.Placements);
        Assert.Null(await sim.AddAsync(2001, new(2, 11), default));
        Assert.Null(await sim.ApplyBatchAsync(new(2, [1001], [new(new(2, 11), true)]), default));
    }
    private static WorkBatchService Service(IWorkBatchStore store) => new(store, NullLogger<WorkBatchService>.Instance);
    private static ArchiveBrowser Browser(IArchiveReader reader) => new(reader, NullLogger<ArchiveBrowser>.Instance);
    private static FolderCreator Creator(IFolderCreator writer) => new(writer, NullLogger<FolderCreator>.Instance);
}
