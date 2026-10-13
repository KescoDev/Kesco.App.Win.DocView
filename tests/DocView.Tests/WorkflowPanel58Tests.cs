using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

[Collection("Database activity")]
public sealed class WorkflowPanel58Tests
{
    private static readonly HashSet<string> Origins = ["https://forms.example.test"];

    [Fact]
    public async Task CreationInitializePaginationAndPrepareSwitchAtBrowserHandoff()
    {
        var f = new Fixture();
        await using var vm = f.Creation();
        using var list = DatabaseActivity.BindPanel(vm, "List", f.List);
        using var browser = DatabaseActivity.BindPanel(vm, "Browser", f.Browser);
        using var unrelated = DatabaseActivity.RoutePanel(f.Unrelated);
        await vm.LoadTypesCommand.ExecuteAsync();
        await vm.LoadTypesCommand.ExecuteAsync(100);
        Assert.Equal(new[] { 0, 100 }, f.Reader.TypeOffsets);
        Assert.All(f.Seen, x => Assert.Equal(f.List, x.Panel));
        f.Seen.Clear(); vm.SelectedTypeId = 10;
        await vm.OpenNewCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormCreationState.EditorOpened, vm.State);
        Assert.Contains(f.Seen, x => x.Operation == "Show");
        Assert.All(f.Seen, x => Assert.Equal(f.Browser, x.Panel));
        Assert.Equal(f.Unrelated, DatabaseActivity.CurrentPanelOwner);
        Assert.Equal(0, DatabaseActivity.ActiveCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ChildChooserMetadataUsesListAndAcceptedRouteRecheckUsesBrowser(int contracts)
    {
        var f = new Fixture(); f.Reader.ContractCount = contracts;
        await using var vm = f.Creation(child: true);
        using var list = DatabaseActivity.BindPanel(vm, "List", f.List);
        using var browser = DatabaseActivity.BindPanel(vm, "Browser", f.Browser);
        using var unrelated = DatabaseActivity.RoutePanel(f.Unrelated);
        await vm.LoadContractsCommand.ExecuteAsync();
        await vm.LoadContractsCommand.ExecuteAsync(100);
        Assert.Equal(new[] { 0, 100 }, f.Reader.ContractOffsets);
        Assert.All(f.Seen, x => Assert.Equal(f.List, x.Panel));
        f.Seen.Clear(); await vm.RecheckRouteCommand.ExecuteAsync();
        Assert.All(f.Seen.Where(x => x.Operation != "Show"), x => Assert.Equal(f.List, x.Panel));
        if (contracts > 1)
        {
            Assert.Equal(ElectronicFormCreationState.ChoosingContract, vm.State);
            Assert.DoesNotContain(f.Seen, x => x.Operation == "Show");
            vm.SelectedContractId = 42; f.Seen.Clear();
            await vm.OpenChildCommand.ExecuteAsync();
            Assert.All(f.Seen.Where(x => x.Operation != "Show"), x => Assert.Equal(f.List, x.Panel));
        }
        Assert.Equal(ElectronicFormCreationState.EditorOpened, vm.State);
        Assert.Contains(f.Seen, x => x.Operation == "Show" && x.Panel == f.Browser);
        f.Seen.Clear(); await vm.RecheckRouteCommand.ExecuteAsync();
        Assert.NotEmpty(f.Seen); Assert.All(f.Seen, x => Assert.Equal(f.Browser, x.Panel));
        Assert.DoesNotContain(f.Seen, x => x.Operation == "Show");
        Assert.Equal(f.Unrelated, DatabaseActivity.CurrentPanelOwner);
    }

    [Fact]
    public async Task EditorInitializeObserveAndRecheckOverrideCallerAndPermitNestedContent()
    {
        var f = new Fixture(); await using var vm = f.Editor();
        using var browser = DatabaseActivity.BindPanel(vm, "Browser", f.Browser);
        using var content = DatabaseActivity.BindPanel(f.ContentProducer, "Content", f.Content);
        using var unrelated = DatabaseActivity.RoutePanel(f.Unrelated);
        await vm.OpenCommand.ExecuteAsync();
        Assert.True(vm.EditorOpened); Assert.All(f.Seen, x => Assert.Equal(f.Browser, x.Panel));
        f.Seen.Clear(); await vm.RecheckRouteCommand.ExecuteAsync();
        Assert.NotEmpty(f.Seen); Assert.All(f.Seen, x => Assert.Equal(f.Browser, x.Panel));
        Assert.DoesNotContain(f.Seen, x => x.Operation == "Show");
        f.Reader.Persisted = true; f.Seen.Clear(); await vm.ObserveSavedCommand.ExecuteAsync();
        Assert.True(vm.PersistedFormObserved);
        Assert.Contains(f.Seen, x => x.Operation == "RefreshOuter" && x.Panel == f.Browser);
        Assert.Contains(f.Seen, x => x.Operation == "RefreshContent" && x.Panel == f.Content);
        Assert.All(f.Seen.Where(x => x.Operation != "RefreshContent"), x => Assert.Equal(f.Browser, x.Panel));
        Assert.Equal(f.Unrelated, DatabaseActivity.CurrentPanelOwner); Assert.Equal(0, DatabaseActivity.ActiveCount);
    }

    [Fact]
    public async Task LateReaderCleanupRetainsListAfterCancellationWhileSecondOwnerRuns()
    {
        var first = new Fixture(); var second = new Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Reader.BeforeTypes = async () => { entered.TrySetResult(); await release.Task; await first.Read("LateReaderCleanup"); };
        await using var vm = first.Creation(); await using var other = second.Creation();
        using var binding = DatabaseActivity.BindPanel(vm, "List", first.List);
        using var browser = DatabaseActivity.BindPanel(vm, "Browser", first.Browser);
        using var otherBinding = DatabaseActivity.BindPanel(other, "List", second.List);
        using var unrelated = DatabaseActivity.RoutePanel(first.Unrelated);
        var pending = vm.LoadTypesCommand.ExecuteAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var stop = vm.DisposeAsync().AsTask(); Assert.False(stop.IsCompleted);
        await other.LoadTypesCommand.ExecuteAsync();
        Assert.All(second.Seen, x => Assert.Equal(second.List, x.Panel));
        release.TrySetResult(); await pending; await stop;
        Assert.Contains(first.Seen, x => x.Operation == "LateReaderCleanup" && x.Panel == first.List);
        Assert.Contains(first.Seen, x => x.Operation == "Clear" && x.Panel == first.Browser);
        Assert.Equal(first.Unrelated, DatabaseActivity.CurrentPanelOwner); Assert.Equal(0, DatabaseActivity.ActiveCount);
    }

    [Fact]
    public async Task ErrorAndUnboundWorkflowCannotBorrowCallerPanel()
    {
        var f = new Fixture(); f.Reader.BeforeTypes = () => throw new DocumentContentException("Synthetic unavailable");
        await using var vm = f.Creation(); using var unrelated = DatabaseActivity.RoutePanel(f.Unrelated);
        await vm.LoadTypesCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormRouteState.Unavailable, vm.LastRouteResult.State);
        Assert.NotEmpty(f.Seen); Assert.All(f.Seen, x => Assert.Null(x.Panel));
        await vm.DisposeAsync(); Assert.Contains(f.Seen, x => x.Operation == "Clear" && x.Panel is null);
        Assert.Equal(f.Unrelated, DatabaseActivity.CurrentPanelOwner); Assert.Equal(0, DatabaseActivity.ActiveCount);
    }

    private sealed class Fixture : IElectronicFormCreationInteraction, IElectronicFormEditorInteraction
    {
        internal readonly Guid List = Guid.NewGuid(), Browser = Guid.NewGuid(), Content = Guid.NewGuid(), Unrelated = Guid.NewGuid();
        internal readonly object ContentProducer = new();
        internal readonly List<(string Operation, Guid? Panel)> Seen = [];
        internal readonly Reader Reader;
        internal readonly DocumentPropertyServiceTests.Store Store = new();
        internal Fixture() { Reader = new(this); Store.BeforeRead = _ => Read("Property"); }
        internal async Task Read(string operation)
        {
            using var activity = await DatabaseActivity.EnterAsync(); await Task.Yield();
            Seen.Add((operation, DatabaseActivity.CurrentPanelOwner));
        }
        internal ElectronicFormCreationViewModel Creation(bool child = false) => new(
            new(Reader, DocumentPropertyServiceTests.Service(Store), new ElectronicFormCreationPolicy(), NullLogger<ElectronicFormCreationService>.Instance),
            this, null, true, child ? new DocumentLinkScope(DocumentPropertyServiceTests.Scope, 1) : null, Origins,
            NullLogger<ElectronicFormCreationViewModel>.Instance);
        internal ElectronicFormEditorViewModel Editor() => new(
            new(DocumentPropertyServiceTests.Service(Store), Reader, new ElectronicFormNavigationPolicy(), NullLogger<ElectronicFormEditorService>.Instance),
            this, DocumentPropertyServiceTests.Scope, 1, true, true, Guid.NewGuid(), null, Origins, NullLogger<ElectronicFormEditorViewModel>.Instance);
        public Task ShowEditorAsync(Uri address, CancellationToken token) => Read("Show");
        public Task ClearAsync(CancellationToken token) => Read("Clear");
        public Task SelectExistingAsync(int documentId, CancellationToken token) => Read("SelectExisting");
        public async Task RefreshContentAsync(int documentId, CancellationToken token)
        { await Read("RefreshOuter"); using var content = DatabaseActivity.RoutePanel(ContentProducer, "Content"); await Read("RefreshContent"); }
    }

    private sealed class Reader(Fixture fixture) : IElectronicFormCreationReader, IElectronicFormReader
    {
        internal readonly List<int> TypeOffsets = [], ContractOffsets = [];
        internal Func<Task>? BeforeTypes;
        internal int ContractCount = 1;
        internal bool Persisted;
        public async Task<ElectronicFormTypePage?> ReadTypesAsync(int? currentPersonId, PageRequest page, CancellationToken token)
        { await fixture.Read("Types"); TypeOffsets.Add(page.Offset); if (BeforeTypes is not null) await BeforeTypes(); return new([new(10, "Type", "https://forms.example.test/edit", false, 1)], true); }
        public async Task<ElectronicFormType?> ReadTypeAsync(int typeId, int? currentPersonId, CancellationToken token)
        { await fixture.Read("Type"); return new(10, "Type", "https://forms.example.test/edit", false, 1); }
        public async Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token)
        { await fixture.Read("Contracts"); ContractOffsets.Add(page.Offset); return new(Enumerable.Range(42, ContractCount).Select(x => new ElectronicFormContract(x, "Contract")).ToArray(), false, "https://forms.example.test/child"); }
        public async Task<ElectronicFormContract?> ReadContractAsync(DocumentReadContext context, int documentId, int contractId, CancellationToken token)
        { await fixture.Read("Contract"); return new(contractId, "Contract"); }
        public async Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { await fixture.Read("Form"); return new(1, 10, Persisted, true, "https://forms.example.test/edit"); }
    }
}
