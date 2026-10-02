using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentWorkTests
{
    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1;DROP")]
    [InlineData("2147483648")]
    public async Task InvalidCodeClearsPreviousDocumentWithoutCallingProvider(string input)
    {
        var simulation = new SimulatedArchiveReader(); var store = new Store(simulation);
        await using var controller = Controller(simulation, store);
        await controller.LoadAsync("2001"); Assert.NotNull(controller.State);
        await controller.LoadAsync(input); Assert.Null(controller.State); Assert.False(controller.CanAddTo(new(1)));
        Assert.Equal(1, store.Reads); Assert.Equal(0, store.Writes);
    }
    [Fact]
    public async Task UnknownAndForeignDocumentHaveNoActionableStateAndReadingDoesNotWrite()
    {
        var simulation = new SimulatedArchiveReader(); var store = new Store(simulation);
        await using var controller = Controller(simulation, store);
        await controller.LoadAsync("1001"); Assert.Equal(2, controller.Locations.Count); Assert.False(controller.CanAddTo(new(1, 11)));
        await controller.LoadAsync("9999"); Assert.Null(controller.State); Assert.Contains("недоступен", controller.Status); Assert.Equal(0, store.Writes);
        Assert.Null(await simulation.ReadAsync(2001, 2, default)); Assert.Null(await simulation.AddAsync(9999, new(1), default));
    }
    [Fact]
    public async Task AddAndReadPreserveOtherMembershipsAndRejectMissingOrForeignDestinations()
    {
        var simulation = new SimulatedArchiveReader(); var service = Service(simulation);
        Assert.Empty((await service.ReadAsync(2001, 1, default))!.Placements);
        Assert.Null(await service.AddAsync(2001, new(1, int.MaxValue), default));
        Assert.Null(await service.AddAsync(2001, new(2, 11), default));
        var first = await service.AddAsync(2001, new(1, 11), default); Assert.True(first!.Created);
        var duplicate = await service.AddAsync(2001, new(1, 11), default); Assert.False(duplicate!.Created); Assert.Equal(first.Placement, duplicate.Placement);
        await service.AddAsync(2001, new(1), default); Assert.Equal(2, (await service.ReadAsync(2001, 1, default))!.Placements.Count);
        Assert.Equal(2001, Assert.Single((await simulation.GetDocumentsAsync(new(1, 11), new(), default)).Items).DocumentId);
        await simulation.DeleteAsync(new(1, 11), default); Assert.Single((await service.ReadAsync(2001, 1, default))!.Placements);
        Assert.NotNull(await simulation.GetDocumentAsync(new(1), 2001, default));
    }
    [Fact]
    public async Task CapturedWriteRejectsOverlappingLookupAndCloseRetainsConfirmedCommit()
    {
        var simulation = new SimulatedArchiveReader(); var store = new Store(simulation) { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var controller = Controller(simulation, store); await controller.LoadAsync("2001");
        var add = controller.AddAsync(new(1, 11)); Assert.Same(add, controller.AddAsync(new(1))); Assert.Same(add, controller.LoadAsync("1001"));
        var close = controller.DisposeAsync().AsTask(); Assert.False(close.IsCompleted); Assert.True(store.Token.IsCancellationRequested);
        store.Completion.SetResult(new(2001, new(251, new(1, 11)), true)); await add; await close;
        Assert.Equal(2001, controller.Receipt!.DocumentId); Assert.True(controller.RequiresOwnerRefresh); Assert.Equal(1, store.Writes);
    }
    [Fact]
    public async Task LostResponseRequiresExplicitReadAndCannotRepeatWrite()
    {
        var simulation = new SimulatedArchiveReader(); var store = new Store(simulation) { LoseResponse = true };
        await using var controller = Controller(simulation, store); await controller.LoadAsync("2001");
        await controller.AddAsync(new(1, 11)); await controller.AddAsync(new(1, 11));
        Assert.True(controller.RequiresRefresh); Assert.True(controller.RequiresOwnerRefresh); Assert.Equal(1, store.Writes);
        await controller.LoadAsync("2001"); Assert.False(controller.RequiresRefresh); Assert.Single(controller.State!.Placements);
        Assert.False(controller.CanAddTo(new(1))); Assert.Equal(1, store.Writes);
    }
    [Fact]
    public async Task CreatesFolderThroughCapturedParentAndReloadsDestinationsBeforeAdd()
    {
        var simulation = new SimulatedArchiveReader(); await using var controller = Controller(simulation, simulation);
        await controller.LoadAsync("2001"); var editor = controller.BeginCreateFolder(new(1, 10));
        Assert.False(controller.CanAddTo(new(1))); await controller.LoadAsync("1001"); Assert.Equal(2001, controller.State!.DocumentId);
        await editor.SaveAsync("new work destination"); await controller.CompleteCreateFolderAsync(editor);
        var destination = editor.SavedFolder!.Key; Assert.Contains(controller.Destinations, x => x.Key == destination);
        await controller.AddAsync(destination); Assert.Equal(destination, Assert.Single(controller.State!.Placements).Folder);
        Assert.True(controller.RequiresOwnerRefresh); Assert.Null(controller.FolderEditor);
    }
    [Fact]
    public async Task MissingTargetAndReadFailureCannotLeaveOldDocumentWritable()
    {
        var simulation = new SimulatedArchiveReader(); var store = new Store(simulation);
        await using var controller = Controller(simulation, store); await controller.LoadAsync("2001");
        await simulation.DeleteAsync(new(1, 11), default); await controller.AddAsync(new(1, 11)); Assert.True(controller.RequiresRefresh);
        store.FailRead = true; await controller.LoadAsync("1001"); Assert.Null(controller.State); Assert.False(controller.CanAddTo(new(1)));
    }
    [Fact]
    public async Task DeadlineCancelsProviderAndInvalidOrPrecancelledRequestsDoNotWrite()
    {
        var simulation = new SimulatedArchiveReader(); var store = new Store(simulation) { Wait = true };
        var service = new DocumentWorkService(store, NullLogger<DocumentWorkService>.Instance, TimeSpan.FromMilliseconds(25));
        await Assert.ThrowsAsync<TimeoutException>(() => service.AddAsync(2001, new(1), default)); Assert.True(store.Token.IsCancellationRequested);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.AddAsync(2001, new(1), new(true)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ReadAsync(0, 1, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddAsync(0, new(1), default));
        Assert.Equal(1, store.Writes);
    }
    [Theory]
    [InlineData(2002, 251, 1, null)]
    [InlineData(2001, 0, 1, null)]
    [InlineData(2001, 251, 2, null)]
    [InlineData(2001, 251, 1, 11)]
    public async Task IncorrectReceiptCannotBePublished(int document, int workId, int employee, int? folder)
    {
        var store = new Store(new()) { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        store.Completion.SetResult(new(document, new(workId, new(employee, folder)), true));
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(store).AddAsync(2001, new(1), default));
    }
    [Fact]
    public async Task InvalidSnapshotAndDuplicatePlacementsAreRejected()
    {
        var store = new Store(new()) { Override = new(2001, "synthetic", 1, [new(1, new(1)), new(2, new(1))]) };
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(store).ReadAsync(2001, 1, default));
        store.Override = new(2002, "synthetic", 1, []);
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(store).ReadAsync(2001, 1, default));
    }
    private static DocumentWorkService Service(IDocumentWorkStore store) => new(store, NullLogger<DocumentWorkService>.Instance);
    private static DocumentWorkViewModel Controller(SimulatedArchiveReader simulation, IDocumentWorkStore store) =>
        new(1, Service(store), new(simulation, NullLogger<ArchiveBrowser>.Instance), new(simulation, NullLogger<FolderCreator>.Instance));
    private sealed class Store(SimulatedArchiveReader simulation) : IDocumentWorkStore
    {
        internal int Reads, Writes; internal CancellationToken Token; internal bool LoseResponse, FailRead, Wait;
        internal TaskCompletionSource<WorkPlacementReceipt?>? Completion; internal DocumentWorkState? Override;
        public async Task<DocumentWorkState?> ReadAsync(int documentId, int employeeId, CancellationToken token)
        { Reads++; if (FailRead) throw new DocumentWorkException("opaque"); return Override ?? await simulation.ReadAsync(documentId, employeeId, token); }
        public async Task<WorkPlacementReceipt?> AddAsync(int documentId, WorkFolderKey destination, CancellationToken token)
        {
            Writes++; Token = token; if (Wait) await Task.Delay(Timeout.Infinite, token);
            if (Completion is not null) return await Completion.Task;
            var result = await simulation.AddAsync(documentId, destination, token);
            if (LoseResponse) throw new DocumentWorkException("opaque"); return result;
        }
    }
}
