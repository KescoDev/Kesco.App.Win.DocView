using System.ComponentModel;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Headless MVVM contracts: framework-neutral commands, observed failures, captured drafts and availability policy.</summary>
public sealed class MvvmTests
{
    [Fact]
    public async Task CommandInstallsOwnershipBeforeNotificationAndRejectsDuplicateWrite()
    {
        int calls = 0, changes = 0; var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var command = new AsyncUiCommand(async (_, _) => { calls++; await gate.Task; }, NullLogger.Instance);
        Task? reentrant = null; command.PropertyChanged += (_, _) => { changes++; if (command.IsRunning) reentrant = command.ExecuteAsync(); };
        var first = command.ExecuteAsync(); Assert.Same(first, reentrant); Assert.Same(first, command.ExecutionTask);
        Assert.Same(first, command.ExecuteAsync()); Assert.False(command.CanExecute(null)); Assert.Equal(1, calls);
        gate.SetResult(); await first; Assert.False(command.IsRunning); Assert.True(command.CanExecute(null)); Assert.True(changes >= 2);
    }
    [Fact]
    public async Task ICommandFailureIsObservedAndOnlySafeErrorIsBound()
    {
        var log = new ProbeLogger(); var original = new InvalidOperationException("private document text"); int failure = 0;
        await using var command = new AsyncUiCommand((_, _) => Task.FromException(original), log, failed: () => failure++);
        ((ICommand)command).Execute(null); await command.ExecutionTask;
        Assert.Equal(1, failure); Assert.Same(original, Assert.Single(log.Exceptions)); Assert.DoesNotContain(original.Message, command.Error);
        Assert.NotEmpty(command.Error); Assert.False(command.IsRunning); Assert.True(command.CanExecute(null));
    }
    [Fact]
    public async Task DisabledCommandDoesNothingAndShutdownCancelsJoinsAcceptedTask()
    {
        bool enabled = false; int calls = 0; CancellationToken token = default;
        var command = new AsyncUiCommand(async (_, ct) => { calls++; token = ct; await Task.Delay(Timeout.Infinite, ct); }, NullLogger.Instance, _ => enabled);
        await command.ExecuteAsync(); Assert.Equal(0, calls); enabled = true; command.NotifyCanExecuteChanged();
        var running = command.ExecuteAsync(); Assert.False(running.IsCompleted); await command.DisposeAsync();
        Assert.True(token.IsCancellationRequested); Assert.True(running.IsCompletedSuccessfully); Assert.Empty(command.Error);
        Assert.False(command.CanExecute(null)); await command.ExecuteAsync(); Assert.Equal(1, calls); await command.DisposeAsync();
    }
    [Fact]
    public async Task FaultyViewSubscriberCannotOrphanCommandCompletion()
    {
        var command = new AsyncUiCommand((_, _) => Task.CompletedTask, NullLogger.Instance);
        PropertyChangedEventHandler bad = (_, _) => throw new InvalidOperationException("subscriber"); command.PropertyChanged += bad;
        await command.ExecuteAsync().WaitAsync(TimeSpan.FromSeconds(1)); Assert.False(command.IsRunning);
        command.PropertyChanged -= bad; await command.DisposeAsync();
    }
    [Fact]
    public async Task PageCommandsExposeBoundsAndRetainInvalidInputWithoutAView()
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var model = new PreviewViewModel(fixture.Catalog);
        Assert.False(model.NextCommand.CanExecute(null)); await model.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.Equal("1", model.PageNumber); Assert.False(model.PreviousCommand.CanExecute(null)); Assert.True(model.NextCommand.CanExecute(null));
        var frame = model.Frame; model.PageNumber = "0"; await model.GoCommand.ExecuteAsync(); Assert.Same(frame, model.Frame); Assert.Equal("0", model.PageNumber); Assert.Contains("от 1 до 3", model.Status);
        model.PageNumber = "2"; await model.GoCommand.ExecuteAsync(); Assert.Equal(1, model.PageIndex); Assert.Equal("2", model.PageNumber);
        await model.LastCommand.ExecuteAsync(); Assert.Equal(2, model.PageIndex); Assert.False(model.NextCommand.CanExecute(null)); Assert.False(model.LastCommand.CanExecute(null));
        Assert.Equal(model.Variants.Count, model.VariantChoices.Count); Assert.Contains("Основное", model.VariantChoices[0].Caption);
        fixture.Authorized = false; await model.RefreshContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.False(model.GoCommand.CanExecute(null)); Assert.False(model.IsImageReady); Assert.Null(model.Frame);
    }
    [Fact]
    public async Task BoundFolderDraftOwnsValidationAndCompletionAvailability()
    {
        var store = new SimulatedArchiveReader(); await using var model = new FolderNameEditorViewModel(
            new FolderCreateViewModel(new(new(1), "Own", [], true), new(store, NullLogger<FolderCreator>.Instance)), NullLogger.Instance);
        model.Name = " "; await model.SaveCommand.ExecuteAsync(); Assert.False(model.IsComplete); Assert.NotEmpty(model.Status); Assert.True(model.SaveCommand.CanExecute(null));
        model.Name = "MVVM folder"; await model.SaveCommand.ExecuteAsync(); Assert.True(model.IsComplete); Assert.False(model.SaveCommand.CanExecute(null));
        Assert.Equal("MVVM folder", Assert.Single((await store.GetWorkspaceAsync(default)).Folders, x => x.Name == "MVVM folder").Name);
        await model.SaveCommand.ExecuteAsync(); Assert.Single((await store.GetWorkspaceAsync(default)).Folders, x => x.Name == "MVVM folder");
    }
    [Fact]
    public async Task ShellPolicyUpdatesOnPortableStateAndKeepsSubstitutionCreationOwnerOnly()
    {
        var store = new SimulatedArchiveReader(); var delegated = new SimulatedSubstitutionArchive(store);
        using var catalogStore = CatalogWorkflowTests.Store(); await using var archive = new ArchiveViewModel(new(delegated, NullLogger<ArchiveBrowser>.Instance));
        await using var workspace = new ArchiveWorkspaceController(archive, new(CatalogWorkflowTests.Browser(catalogStore)));
        await using var folders = new FolderController(archive, new(store, NullLogger<FolderRenamer>.Instance), new(store, NullLogger<FolderCreator>.Instance));
        await using var shell = new ArchiveShellViewModel(workspace, archive, folders, null, new(true, true, true, true, true, true, true), NullLogger.Instance);
        var create = shell.Register("Archive.CreateFolder", () => Task.CompletedTask); int events = 0; create.CanExecuteChanged += (_, _) => events++;
        await archive.RefreshAsync(); Assert.True(create.CanExecute(null)); Assert.Equal(1, shell.OwnEmployeeId);
        var editor = folders.BeginCreate(); Assert.False(create.CanExecute(null)); Assert.True(events > 0); await folders.CompleteAsync(editor); Assert.True(create.CanExecute(null));
        await workspace.SelectAsync(archive.Folders.Single(x => x.Key.EmployeeId == 2)); Assert.False(create.CanExecute(null)); Assert.Equal(2, shell.WorkEmployeeId);
        Assert.True(shell.CanOpenDocumentWork); Assert.True(shell.CanOpenSearch); shell.UpdateViewState(new(WorkDialogOpen: true)); Assert.False(shell.CanOpenSearch);
        shell.UpdateViewState(new(Closing: true)); Assert.False(shell.CanOpenDocumentWork); Assert.False(create.CanExecute(null));
    }
    [Theory]
    [InlineData("", 100)]
    [InlineData("1;0", 100)]
    [InlineData("1;-2", 100)]
    [InlineData("1;wat", 100)]
    [InlineData("1;2", 1)]
    public void InvalidIdentityDraftHasNoPartialSelection(string input, int maximum)
    { Assert.False(IdentityInput.TryParse(input, maximum, out var ids, out var error)); Assert.Empty(ids); Assert.NotEmpty(error); }
    [Fact]
    public void IdentityDraftRetainsFirstSeenOrderAndOriginalLimitBeforeDeduplication()
    {
        Assert.True(IdentityInput.TryParse("2;1,2\n3", 100, out var ids, out _)); Assert.Equal(new[] { 2, 1, 3 }, ids);
        Assert.False(IdentityInput.TryParse(string.Join(';', Enumerable.Repeat(1, 101)), 100, out ids, out _)); Assert.Empty(ids);
    }
    [Fact]
    public async Task SharedMembershipValidationAndCancelledConfirmationNeverWrite()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = new SharedFolderService(store, store, NullLogger<SharedFolderService>.Instance);
        var key = new SharedFolderKey(3, 302); var controller = new SharedFolderCommandsController(service, sharedFolder: key); int confirmations = 0;
        await using var model = new SharedFolderMembershipViewModel(controller, false, [1001], () => { confirmations++; return Task.FromResult(false); }, NullLogger.Instance);
        await model.RefreshCommand.ExecuteAsync(); var before = (await service.ReadDocumentsAsync(key, new(), default))!.Items.Count;
        model.Input = "1001;invalid"; await model.ApplyCommand.ExecuteAsync(); Assert.Equal(0, confirmations); Assert.NotEmpty(model.Status);
        model.Input = "1001"; await model.ApplyCommand.ExecuteAsync(); Assert.Equal(1, confirmations); Assert.Equal(0, controller.CommittedVersion);
        Assert.Equal(before, (await service.ReadDocumentsAsync(key, new(), default))!.Items.Count); Assert.Equal("1001", model.Input);
    }
    [Fact]
    public async Task SharedApplyCapturesDraftBeforeConfirmationAndReadOnlyCannotEnableApply()
    {
        var store = new SimulatedSharedFolderStore(new SimulatedArchiveReader()); var service = new SharedFolderService(store, store, NullLogger<SharedFolderService>.Instance);
        var key = new SharedFolderKey(3, 302); var controller = new SharedFolderCommandsController(service, sharedFolder: key);
        var choice = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var model = new SharedFolderMembershipViewModel(controller, false, [1001], () => choice.Task, NullLogger.Instance);
        await model.RefreshCommand.ExecuteAsync(); var apply = model.ApplyCommand.ExecuteAsync(); Assert.False(model.IsInputEnabled); Assert.False(model.RefreshCommand.CanExecute(null));
        model.Input = "1002"; choice.SetResult(true); await apply; Assert.Equal(1, controller.CommittedVersion);
        var docs = (await service.ReadDocumentsAsync(key, new(), default))!.Items; Assert.DoesNotContain(docs, x => x.DocumentId == 1001); Assert.Contains(docs, x => x.DocumentId == 1002); Assert.Empty(model.Input);
        await using var readOnly = new SharedFolderMembershipViewModel(new(service, sharedFolder: new(3, 301)), true, [1004], () => Task.FromResult(true), NullLogger.Instance);
        await readOnly.RefreshCommand.ExecuteAsync(); Assert.False(readOnly.ApplyCommand.CanExecute(null)); Assert.Contains("только чтение", readOnly.Details);
    }
    [Fact]
    public async Task ReadOnlySelectionRetryPreservesEditedXmlAndRequiresExplicitPickEvenForOneRow()
    {
        var found = new SimulatedFoundSearchStore([new(1, "One", "", "", null), new(2, "Two", "", "", null)]);
        var reader = new SimulatedSearchResultsReader(found, new Dictionary<int, ISavedQueryStore>(), [DocumentViewerContentTests.Details(1), DocumentViewerContentTests.Details(2)]);
        var results = new SearchResultsBrowser(reader, NullLogger<SearchResultsBrowser>.Instance); int edits = 0, picks = 0;
        var seen = new List<string>(); string edited = "<Options><Option name='КодДокумента' value='2'/></Options>";
        var views = new DocumentSelectionViews((_, xml, _) =>
        { seen.Add(xml); edits++; return Task.FromResult<ReviewedDocumentSelection?>(new(edited, new([new DocumentIdsCriterion([edits])], FoundSearchMode.Replace), "reviewed")); },
            _ => throw new InvalidOperationException("Unexpected zero-result decision"), async (picker, _, token) =>
            { picks++; Assert.Single(picker.Documents); if (picks == 1) return new(true, null); await picker.SelectAsync(2, token); return new(false, await picker.AcceptAsync(token)); });
        var model = new SourceDocumentSelectionViewModel(new(new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter())), results, views, NullLogger.Instance);
        var chosen = await model.ChooseAsync(1, "1", default); Assert.Equal(2, chosen!.DocumentId); Assert.Equal(2, picks); Assert.Equal(edited, seen[1]); Assert.Equal(edited, model.DraftXml); Assert.False(model.IsBusy);
        Assert.Empty((await found.ReadAsync(new(), default)).Items);
    }
    [Fact]
    public async Task ZeroResultCancellationDoesNotOpenAnotherViewOrMutateFound()
    {
        var found = new SimulatedFoundSearchStore([new(1, "One", "", "", null)]);
        var reader = new SimulatedSearchResultsReader(found, new Dictionary<int, ISavedQueryStore>(), [DocumentViewerContentTests.Details(1)]);
        using var cancellation = new CancellationTokenSource(); int edits = 0, confirmations = 0;
        var views = new DocumentSelectionViews((_, xml, _) => { edits++; return Task.FromResult<ReviewedDocumentSelection?>(new(xml, new([new DocumentIdsCriterion([999])], FoundSearchMode.Replace), "empty")); },
            _ => { confirmations++; cancellation.Cancel(); return Task.FromResult(true); }, (_, _, _) => throw new InvalidOperationException("Unexpected picker"));
        var model = new SourceDocumentSelectionViewModel(new(new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter())), new(reader, NullLogger<SearchResultsBrowser>.Instance), views, NullLogger.Instance);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => model.ChooseAsync(1, "999", cancellation.Token)); Assert.Equal(1, edits); Assert.Equal(1, confirmations); Assert.False(model.IsBusy);
        Assert.Empty((await found.ReadAsync(new(), default)).Items);
    }
    private sealed class ProbeLogger : ILogger
    {
        internal List<Exception> Exceptions = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (exception is not null) Exceptions.Add(exception); }
    }
}
