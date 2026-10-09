using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Real portable form services/commands observe routing, reauthorization, cancellation and persistence separately.</summary>
public sealed class CommittedFormRouteTests
{
    private static readonly IReadOnlySet<string> Origins = new HashSet<string>(StringComparer.Ordinal) { "https://forms.example.test" };

    [Fact]
    public async Task OwnedEditorAcceptanceDoesNotConfirmServerPersistenceAndRecheckDoesNotReplaceIt()
    {
        var ports = new Ports(); await using var model = ports.Editor();
        await model.OpenCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormRouteState.EditorOpened, model.LastRouteResult.State);
        Assert.False(model.LastRouteResult.PersistedFormConfirmed);
        await model.RecheckRouteCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormRouteState.EditorOpened, model.LastRouteResult.State);
        Assert.Equal(1, ports.Shows); Assert.Equal(2, ports.FormReads); Assert.Equal(0, ports.Properties.Saves);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReusedEditorRereadsRevokedOrChangedRouteBeforeAccepting(bool revoke)
    {
        var ports = new Ports(); await using var model = ports.Editor(); await model.OpenCommand.ExecuteAsync();
        if (revoke) ports.Properties.Denied = true;
        else ports.Metadata = ports.Metadata! with { UrlTemplate = "https://forms.example.test/changed" };
        await model.RecheckRouteCommand.ExecuteAsync();
        Assert.Equal(revoke ? ElectronicFormRouteState.Denied : ElectronicFormRouteState.Conflict, model.LastRouteResult.State);
        Assert.Equal(1, ports.Shows); Assert.Equal(1, ports.Clears); Assert.Equal(0, ports.Properties.Saves);
    }

    [Fact]
    public async Task SelectionFailureCannotPublishPersistedRouteOrSuccessfulOptionalReceipt()
    {
        var ports = new Ports { SelectionFailure = true };
        ports.Properties.Current = ports.Properties.Current! with { HasElectronicData = true };
        ports.Metadata = ports.Metadata! with { HasElectronicData = true };
        await using var model = ports.Editor(); await model.OpenCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormRouteState.Unavailable, model.LastRouteResult.State);
        Assert.False(model.PersistedFormObserved); Assert.False(model.LastRouteResult.Accepted);
        Assert.Equal(1, ports.Selections); Assert.Equal(0, ports.Shows); Assert.Equal(0, ports.Properties.Saves);
    }

    [Fact]
    public async Task ActualPersistedSelectionIsDistinctFromNewEditorNavigation()
    {
        var ports = new Ports(); ports.Properties.Current = ports.Properties.Current! with { HasElectronicData = true };
        ports.Metadata = ports.Metadata! with { HasElectronicData = true };
        await using var model = ports.Editor(); await model.OpenCommand.ExecuteAsync();
        Assert.True(model.LastRouteResult.PersistedFormConfirmed); Assert.Equal(ElectronicFormRouteState.SelectedPersisted, model.LastRouteResult.State);
        Assert.Equal(1, ports.Selections); Assert.Equal(0, ports.Shows); Assert.Equal(0, ports.Properties.Saves);
    }

    [Fact]
    public async Task MissingConfiguredUrlRefusesBeforeDisplayAndDoesNotImplySaveFailure()
    {
        var ports = new Ports(); ports.Metadata = ports.Metadata! with { UrlTemplate = "" };
        var receipt = new DocumentSaveResult(Guid.NewGuid(), DocumentSaveOutcome.Committed, DocumentSavePhase.Completed,
            new(1, 51), DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.PropertiesAndPersons,
            DocumentSaveIssue.None, []) { Backend = DocumentSaveBackend.NativeArchive };
        await using var model = ports.Editor(); await model.OpenCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormRouteState.Unavailable, model.LastRouteResult.State); Assert.Equal(0, ports.Shows);
        var displayed = receipt with { FollowUpIssues = [model.LastRouteResult.SaveIssue] };
        Assert.True(displayed.CanCheckpointNativeSource); Assert.Same(receipt.Identities, displayed.Identities);
        Assert.Equal(receipt.OperationId, displayed.OperationId); Assert.Equal(0, ports.Properties.Saves);
    }

    [Fact]
    public async Task CloseCancelsAndJoinsAnActiveDisplayBeforeAnyAcceptedRoute()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); bool drained = false;
        var ports = new Ports { BeforeShow = async token => { entered.TrySetResult(); try { await Task.Delay(Timeout.Infinite, token); } finally { drained = true; } } };
        var model = ports.Editor(); var opening = model.OpenCommand.ExecuteAsync(); await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await model.DisposeAsync(); await opening;
        Assert.True(drained); Assert.Equal(ElectronicFormRouteState.Cancelled, model.LastRouteResult.State);
        Assert.False(model.EditorOpened); Assert.Equal(1, ports.Clears); Assert.Equal(0, ports.Properties.Saves);
    }

    [Fact]
    public async Task LateFailureIsObservedAfterAcceptanceWithoutInventingPersistedData()
    {
        var ports = new Ports(); await using var model = ports.Editor(); await model.OpenCommand.ExecuteAsync();
        model.NotifyEditorFailure(); Assert.Equal(ElectronicFormRouteState.Failed, model.LastRouteResult.State);
        Assert.False(model.EditorOpened); Assert.False(model.LastRouteResult.PersistedFormConfirmed); Assert.Equal(0, ports.Properties.Saves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChildRecheckPreservesUnchangedBrowserButRejectsRevokedCapturedContract(bool revoke)
    {
        var ports = new Ports(); await using var model = ports.Child(); await model.OpenChildCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormRouteState.EditorOpened, model.LastRouteResult.State);
        ports.ContractRevoked = revoke; await model.RecheckRouteCommand.ExecuteAsync();
        Assert.Equal(revoke ? ElectronicFormRouteState.Conflict : ElectronicFormRouteState.EditorOpened, model.LastRouteResult.State);
        Assert.Equal(1, ports.Shows); Assert.False(model.LastRouteResult.PersistedFormConfirmed); Assert.Equal(0, ports.Properties.Saves);
    }

    [Fact]
    public async Task ChildWithoutEligibleContractCannotBecomeAnAcceptedChooserOrEditor()
    {
        var ports = new Ports { NoContract = true }; await using var model = ports.Child(); await model.OpenChildCommand.ExecuteAsync();
        Assert.Equal(ElectronicFormRouteState.Unavailable, model.LastRouteResult.State); Assert.False(model.LastRouteResult.Accepted);
        Assert.Equal(0, ports.Shows); Assert.Equal(0, ports.Properties.Saves);
    }

    private sealed class Ports : IElectronicFormReader, IElectronicFormCreationReader, IElectronicFormEditorInteraction, IElectronicFormCreationInteraction
    {
        internal readonly DocumentPropertyServiceTests.Store Properties = new();
        internal ElectronicFormMetadata? Metadata = new(1, 10, false, true, "https://forms.example.test/edit");
        internal int Shows, Selections, Clears, FormReads;
        internal bool SelectionFailure, ContractRevoked, NoContract;
        internal Func<CancellationToken, Task>? BeforeShow;
        internal ElectronicFormEditorViewModel Editor() => new(new(DocumentPropertyServiceTests.Service(Properties), this, new ElectronicFormNavigationPolicy(),
            NullLogger<ElectronicFormEditorService>.Instance), this, new DocumentNodeContext(1), 1, false, false, Guid.Empty, null, Origins, NullLogger<ElectronicFormEditorViewModel>.Instance);
        internal ElectronicFormCreationViewModel Child() => new(new(this, DocumentPropertyServiceTests.Service(Properties), new ElectronicFormCreationPolicy(),
            NullLogger<ElectronicFormCreationService>.Instance), this, null, false, new(new DocumentNodeContext(1), 1), Origins, NullLogger<ElectronicFormCreationViewModel>.Instance);
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token) { FormReads++; return Task.FromResult(Metadata); }
        public Task<ElectronicFormTypePage?> ReadTypesAsync(int? person, PageRequest page, CancellationToken token) => Task.FromResult<ElectronicFormTypePage?>(null);
        public Task<ElectronicFormType?> ReadTypeAsync(int type, int? person, CancellationToken token) => Task.FromResult<ElectronicFormType?>(null);
        public Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int document, PageRequest page, CancellationToken token) =>
            Task.FromResult<ElectronicFormContractPage?>(new(NoContract ? [] : [new(42, "Contract")], false, "https://forms.example.test/child"));
        public Task<ElectronicFormContract?> ReadContractAsync(DocumentReadContext context, int document, int contract, CancellationToken token) =>
            Task.FromResult<ElectronicFormContract?>(ContractRevoked ? null : new(42, "Contract"));
        public async Task ShowEditorAsync(Uri address, CancellationToken token) { Shows++; if (BeforeShow is not null) await BeforeShow(token); }
        public Task SelectExistingAsync(int document, CancellationToken token) { Selections++; if (SelectionFailure) throw new DocumentContentException("Controlled selection refused."); return Task.CompletedTask; }
        public Task RefreshContentAsync(int document, CancellationToken token) => Task.CompletedTask;
        public Task ClearAsync(CancellationToken token) { Clears++; return Task.CompletedTask; }
    }
}
