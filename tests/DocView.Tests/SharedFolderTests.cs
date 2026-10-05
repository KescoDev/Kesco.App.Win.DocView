using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Shared-folder contracts without DB/WPF: grants are distinct from substitution and document-content permissions.</summary>
public sealed class SharedFolderTests
{
    private static SharedFolderService Service(SimulatedSharedFolderStore store) => new(store, store, NullLogger<SharedFolderService>.Instance);
    private static SharedFolderKey Full => new(3, 302);
    private static SharedFolderKey ReadOnly => new(3, 301);
    private static WorkFolderKey Own => new(1, 11);
    private static WorkMembershipChange Change(int id, bool present = true) => new(id, Full.Membership, present);

    [Fact]
    public async Task InheritanceCombinesOverlapsWithoutOwnerRootOrDuplicateNodes()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = Service(store);
        var rows = await service.ReadFoldersAsync(default); Assert.Equal(3, rows.Count); Assert.Equal(SharedFolderAccess.ReadOnly, rows.Single(x => x.Key == ReadOnly).Access);
        Assert.Equal(SharedFolderAccess.FullAccess, rows.Single(x => x.Key.FolderId == 303).Access);
        store.SetIncomingGrant(302, null); Assert.All(await service.ReadFoldersAsync(default), x => Assert.Equal(SharedFolderAccess.ReadOnly, x.Access));
        store.SetIncomingGrant(302, SharedFolderAccess.FullAccess); store.SetIncomingGrant(301, null);
        rows = await service.ReadFoldersAsync(default); Assert.Equal(2, rows.Count); Assert.Null(rows.Single(x => x.Key == Full).ParentId);
        Assert.Null(await service.ReadDocumentsAsync(ReadOnly, new(), default));
    }

    [Fact]
    public async Task BoundedPagesAndHiddenDocumentsRemainIndependentOfFullAccess()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = Service(store);
        var page = await service.ReadDocumentsAsync(ReadOnly, new(), default); Assert.Equal(100, page!.Items.Count); Assert.True(page.HasMore);
        Assert.Equal(25, (await service.ReadDocumentsAsync(ReadOnly, new(100), default))!.Items.Count);
        Assert.Empty((await service.ReadDocumentsAsync(new(3, 303), new(), default))!.Items);
        store.SetDocumentVisible(1001, false); Assert.Null(await service.ReadDocumentAsync(Full, 1001, default));
        Assert.Null(await service.ChangeAsync(Full, [Change(1001, false), Change(1004)], default));
        Assert.DoesNotContain((await service.ReadDocumentsAsync(Full, new(), default))!.Items, x => x.DocumentId == 1004);
        Assert.Null(await service.ReadDocumentsAsync(new(2, 302), new(), default));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SharedFolderKey(3, 0));
    }

    [Fact]
    public async Task ReadOnlyAndRevokedMembershipWritesCannotAffectForeignOrOwnWork()
    {
        var own = new SimulatedArchiveReader(); var store = new SimulatedSharedFolderStore(own); var service = Service(store);
        Assert.Null(await service.ChangeAsync(ReadOnly, [new(1001, ReadOnly.Membership, false)], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAsync(Full, [new(1001, new(1), false)], default));
        store.SetIncomingGrant(302, null); Assert.Null(await service.ChangeAsync(Full, [Change(1004)], default));
        Assert.NotNull(await own.GetDocumentAsync(new(1), 1001, default)); Assert.Equal(3, (await service.ReadDocumentsAsync(Full, new(), default))!.Items.Count);
    }

    [Fact]
    public async Task SharedReceiptAndWholeHistoryPreservePreexistingMembershipsAndRecheckGrant()
    {
        var own = new SimulatedArchiveReader(); var store = new SimulatedSharedFolderStore(own); var service = Service(store);
        var history = new WorkHistory(new(own, NullLogger<WorkBatchService>.Instance), shared: service);
        var receipt = await service.ChangeAsync(Full, [Change(1001), Change(1004), Change(1005)], default);
        Assert.Equal(2, receipt!.Added); Assert.Equal(0, receipt.Removed); history.RecordShared(Full, receipt);
        Assert.IsType<SharedWorkHistoryEntry>(Assert.Single(history.Undo));
        Assert.Empty((await service.ChangeAsync(Full, [Change(1004)], default))!.Changes);
        store.SetIncomingGrant(302, null); Assert.Equal(0, await history.ReplayAsync(false, 1, default)); Assert.Single(history.Undo);
        store.SetIncomingGrant(302, SharedFolderAccess.FullAccess); Assert.Equal(1, await history.ReplayAsync(false, 1, default));
        Assert.Equal(new[] { 1001, 1002, 1003 }, (await service.ReadDocumentsAsync(Full, new(), default))!.Items.Select(x => x.DocumentId));
        Assert.Equal(1, await history.ReplayAsync(true, 1, default)); Assert.NotNull(await own.GetDocumentAsync(new(1), 1004, default));
    }

    [Fact]
    public async Task FaultAndCancellationPublishNoPartialMembershipOrGrantBatch()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = Service(store);
        store.BeforeCommit = () => throw new IOException("fixture");
        await Assert.ThrowsAsync<IOException>(() => service.ChangeAsync(Full, [Change(1001, false), Change(1004)], default));
        Assert.Equal(3, (await service.ReadDocumentsAsync(Full, new(), default))!.Items.Count);
        await Assert.ThrowsAsync<IOException>(() => service.EditGrantsAsync(Own, [new(2, SharedFolderAccess.ReadOnly, null), new(3, SharedFolderAccess.FullAccess, null)], default));
        Assert.Empty((await service.ReadGrantsAsync(Own, default))!);
        using var cancellation = new CancellationTokenSource(); store.BeforeCommit = cancellation.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ChangeAsync(Full, [Change(1004)], cancellation.Token));
        Assert.Equal(3, (await service.ReadDocumentsAsync(Full, new(), default))!.Items.Count);
    }

    [Fact]
    public async Task LaterIndividualGrantFaultRetainsPrefixAndQuarantinesUiUntilExplicitRead()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = Service(store);
        await using var model = new SharedFolderCommandsViewModel(service, ownerFolder: Own); await model.LoadAsync();
        store.BeforeGrantWrite = recipient => { if (recipient == 3) throw new IOException("Stand second-recipient fault"); };
        await model.AddRecipientsAsync([2, 3]);
        Assert.True(model.IsUncertain); Assert.False(model.Available); Assert.Equal(0, model.CommittedVersion);
        Assert.Contains("Подтверждено операций: 1", model.Status); Assert.Empty(model.Grants);
        Assert.Equal(2, Assert.Single((await service.ReadGrantsAsync(Own, default))!).RecipientId);
        await model.AddRecipientsAsync([2, 3]); Assert.Single((await service.ReadGrantsAsync(Own, default))!);
        await model.LoadAsync(); Assert.False(model.IsUncertain); Assert.True(model.Available); Assert.Equal(2, Assert.Single(model.Grants).RecipientId);
        store.BeforeGrantWrite = null; await model.AddRecipientsAsync([2, 3]); Assert.Equal(2, model.Grants.Count); Assert.Equal(1, model.CommittedVersion);
    }

    [Fact]
    public async Task LostSimulatorGrantResponseRetainsActualEffectWithoutInventedConfirmedPrefix()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = Service(store);
        store.AfterGrantWrite = _ => throw new IOException("Stand lost first acknowledgement");
        var error = await Assert.ThrowsAsync<SharedFolderException>(() => service.EditGrantsAsync(Own,
            [new(2, SharedFolderAccess.ReadOnly, null), new(3, SharedFolderAccess.ReadOnly, null)], default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(0, error.ConfirmedCount);
        Assert.Equal(2, Assert.Single((await service.ReadGrantsAsync(Own, default))!).RecipientId);
    }

    [Fact]
    public async Task DirectGrantPreflightStaleSetAndOriginalSameRightsAuditPreserveCurrentState()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = Service(store);
        var added = await service.EditGrantsAsync(Own, [new(2, SharedFolderAccess.ReadOnly, null), new(3, SharedFolderAccess.ReadOnly, null)], default);
        var first = added.Grants[0]; var second = added.Grants[1];
        var repeated = await service.EditGrantsAsync(Own, [new(first.RecipientId, first.Access, first)], default);
        Assert.Equal(SharedGrantOutcome.Completed, repeated.Outcome); Assert.True(repeated.Grants.Single(x => x.RecipientId == first.RecipientId).ModifiedUtc > first.ModifiedUtc);
        Assert.Equal(SharedGrantOutcome.Duplicate, (await service.EditGrantsAsync(Own, [new(2, SharedFolderAccess.FullAccess, null)], default)).Outcome);
        var updated = await service.EditGrantsAsync(Own, [new(second.RecipientId, SharedFolderAccess.FullAccess, second)], default);
        Assert.Equal(SharedGrantOutcome.Stale, (await service.EditGrantsAsync(Own, [new(first.RecipientId, null, first), new(second.RecipientId, null, second)], default)).Outcome);
        Assert.Equal(2, (await service.ReadGrantsAsync(Own, default))!.Count);
        Assert.Equal(SharedGrantOutcome.Completed, (await service.EditGrantsAsync(Own, updated.Grants.Select(x => new SharedGrantEdit(x.RecipientId, null, x)).ToArray(), default)).Outcome);
        Assert.Empty((await service.ReadGrantsAsync(Own, default))!); Assert.Null(await service.ReadGrantsAsync(new(2, 11), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReadGrantsAsync(new(1), default));
    }

    [Fact]
    public async Task ControllerKeepsUnknownWriteQuarantinedUntilExplicitReadAndRegistersSharedHistory()
    {
        var own = new SimulatedArchiveReader(); var store = new SimulatedSharedFolderStore(own); var service = Service(store);
        await using var history = new WorkHistoryViewModel(new(new(own, NullLogger<WorkBatchService>.Instance), shared: service));
        await using var commands = new SharedFolderCommandsViewModel(service, sharedFolder: Full, history: history);
        await commands.LoadAsync(); Assert.True(commands.Available); store.BeforeCommit = () => throw new IOException();
        await commands.ChangeAsync([1004], true); Assert.True(commands.IsUncertain); Assert.Empty(history.Undo);
        store.BeforeCommit = null; await commands.ChangeAsync([1004], true); Assert.Empty(history.Undo);
        await commands.LoadAsync(); Assert.False(commands.IsUncertain); await commands.ChangeAsync([1004], true); Assert.Single(history.Undo);
        await commands.ChangeAsync([1004], true); Assert.Single(history.Undo); Assert.True(commands.NeedsRefresh);
    }

    [Fact]
    public async Task OwnerControllerAddsReadOnlyDoesNotDowngradeExistingAndRejectsSubstituteOwner()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = Service(store);
        await using var commands = new SharedFolderCommandsViewModel(service, ownerFolder: Own); await commands.LoadAsync();
        await commands.AddRecipientsAsync([2, 3]); Assert.All(commands.Grants, x => Assert.Equal(SharedFolderAccess.ReadOnly, x.Access));
        await commands.SetAccessAsync(commands.Grants, SharedFolderAccess.FullAccess); await commands.AddRecipientsAsync([2]); Assert.All(commands.Grants, x => Assert.Equal(SharedFolderAccess.FullAccess, x.Access));
        var original = commands.Grants; await commands.RemoveAsync(original); Assert.Empty(commands.Grants);
        await using var foreign = new SharedFolderCommandsViewModel(service, ownerFolder: new(2, 11)); await foreign.LoadAsync(); Assert.False(foreign.Available);
    }

    [Fact]
    public async Task LazySharedNavigationPagesAndRevocationClearCardsAndRows()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); await using var controller = new SharedFoldersViewModel(Service(store));
        Assert.False(controller.Loaded); Assert.Single(controller.Root.Children); Assert.True(controller.Root.Children[0].IsPlaceholder);
        await controller.ExpandAsync(); Assert.True(controller.Loaded); var read = Assert.Single(controller.Root.Children); await controller.SelectAsync(read);
        Assert.Equal(100, controller.Documents.Count); await controller.SelectDocumentAsync(1001); Assert.NotNull(controller.Details);
        await controller.PageAsync(1); Assert.Equal(25, controller.Documents.Count); Assert.Null(controller.Details);
        store.SetIncomingGrant(301, null); await controller.RefreshAsync(); Assert.Null(controller.Selected); Assert.Empty(controller.Documents); Assert.Null(controller.Details);
        Assert.Single(controller.Root.Children); Assert.Equal(302, controller.Root.Children[0].Folder!.Key.FolderId);
    }

    [Fact]
    public async Task WorkspaceUsesDistinctSharedContextAndNeverCapturesOwnerWorkRows()
    {
        var own = new SimulatedArchiveReader(); var store = new SimulatedSharedFolderStore(own); using var catalog = CatalogDemo.Create(own); catalog.SharedSource = store;
        await using var work = new ArchiveViewModel(new(own, NullLogger<ArchiveBrowser>.Instance)); await work.RefreshAsync();
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(new(catalog, catalog, catalog, catalog, NullLogger<CatalogBrowser>.Instance)), shared: new(Service(store)));
        await workspace.Shared!.ExpandAsync(); await workspace.SelectAsync(workspace.Shared.Root.Children[0]); Assert.True(workspace.IsShared); Assert.False(workspace.IsWork);
        Assert.IsType<SharedDocumentContext>(workspace.ReadContext); Assert.Empty(workspace.CaptureWorkSelection()); Assert.All(workspace.Documents, x => Assert.Null(x.Work));
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]); Assert.NotNull(workspace.Details); Assert.Single(workspace.CaptureSharedSelection());
        store.SetIncomingGrant(301, null); await workspace.RefreshAsync(); Assert.Null(workspace.ReadContext); Assert.Null(workspace.Details); Assert.Empty(workspace.Documents);
        await workspace.SelectAsync(work.Folders[0]); Assert.True(workspace.IsWork); Assert.False(workspace.IsShared); Assert.IsType<WorkDocumentContext>(workspace.ReadContext);
    }

    [Fact]
    public async Task SharedMessageAndLookupAdaptersRecheckRevokedMembership()
    {
        var own = new SimulatedArchiveReader(); var store = new SimulatedSharedFolderStore(own); using var catalog = CatalogDemo.Create(own); catalog.SharedSource = store;
        var messages = new SimulatedCatalogMessageReader(own, catalog, shared: store); var context = new SharedDocumentContext(Full);
        Assert.NotNull(await messages.ReadInContextAsync(context, 1001, new(), default));
        Assert.NotEmpty((await catalog.ReadDocumentPeopleAsync(context, 1001, new(), default)).Items);
        store.SetIncomingGrant(301, null); store.SetIncomingGrant(302, null);
        Assert.Null(await messages.ReadInContextAsync(context, 1001, new(), default)); Assert.Empty((await catalog.ReadDocumentPeopleAsync(context, 1001, new(), default)).Items);
    }
}
