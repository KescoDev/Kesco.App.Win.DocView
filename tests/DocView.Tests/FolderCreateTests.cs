using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class FolderCreateTests
{
    [Fact]
    public async Task CreationNormalizesControlsButRejectsOversizeWithoutTruncationOrProviderCall()
    {
        var provider = new Creator(); var useCase = UseCase(provider);
        Assert.Equal("два  слова", FolderName.ForCreation(" \tдва  слова\r\n "));
        await Assert.ThrowsAsync<ArgumentException>(() => useCase.CreateAsync(new(1), " \t ", default));
        await Assert.ThrowsAsync<ArgumentException>(() => useCase.CreateAsync(new(1), new('я', 51), default));
        Assert.Equal(0, provider.Calls);
        var result = await useCase.CreateAsync(new(1), new('я', 50), default);
        Assert.Equal(new string('я', 50), result!.Name); Assert.Null(result.ParentId);
    }

    [Fact]
    public async Task CapturedParentAndSharedSavePreventDuplicateWritesButDefaultNameStillCreates()
    {
        var provider = new Creator { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var edit = new FolderCreateViewModel(new(new(1, 10), "parent", [], true), UseCase(provider));
        var save = edit.SaveAsync(edit.InitialName); var duplicate = edit.SaveAsync("other");
        Assert.Same(save, duplicate); Assert.Equal(1, provider.Calls); Assert.Equal(new WorkFolderKey(1, 10), provider.Parent);
        provider.Completion.SetResult(new(new(1, 20), 10, "Новая папка", 3));
        await save; Assert.True(edit.IsComplete); Assert.False(edit.IsBusy); Assert.Equal("Новая папка", edit.SavedFolder!.Name);
    }

    [Fact]
    public async Task ReadOnlyParentCannotOpenEditorAndInvalidInputCanBeCorrected()
    {
        var provider = new Creator();
        Assert.Throws<ArgumentException>(() => new FolderCreateViewModel(new(new(2), "foreign", []), UseCase(provider)));
        await using var edit = new FolderCreateViewModel(new(new(1), "own", [], true), UseCase(provider));
        await edit.SaveAsync(" "); Assert.Equal("Введите название папки.", edit.Error);
        await edit.SaveAsync(new('x', 51)); Assert.Contains("50", edit.Error); Assert.False(edit.RequiresRefresh);
        await edit.SaveAsync("valid"); Assert.True(edit.IsComplete); Assert.Equal(1, provider.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnavailableParentOrWriteErrorRequireReconciliationBeforeAnyRetry(bool failure)
    {
        var provider = new Creator { Unavailable = !failure, Failure = failure ? new FolderWriteException("opaque") : null };
        await using var edit = new FolderCreateViewModel(new(new(1), "own", [], true), UseCase(provider));
        await edit.SaveAsync("new"); await edit.SaveAsync("retry");
        Assert.True(edit.RequiresRefresh); Assert.False(edit.IsComplete); Assert.Equal(1, provider.Calls); Assert.NotEmpty(edit.Error);
    }

    [Fact]
    public async Task ClosingCancelsAndObservesSharedTaskWithoutDiscardingConfirmedCommit()
    {
        var provider = new Creator { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var edit = new FolderCreateViewModel(new(new(1), "own", [], true), UseCase(provider));
        var save = edit.SaveAsync("new"); var close = edit.DisposeAsync().AsTask();
        Assert.Same(close, edit.DisposeAsync().AsTask()); Assert.True(provider.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        provider.Completion.SetResult(new(new(1, 20), null, "stored", 3));
        await save; await close; Assert.True(edit.IsComplete); Assert.False(edit.RequiresRefresh);
    }

    [Fact]
    public async Task DeadlineCancelsProviderAndCancelledInputNeverStartsWrite()
    {
        var provider = new Creator { WaitForCancellation = true };
        var useCase = new FolderCreator(provider, NullLogger<FolderCreator>.Instance, TimeSpan.FromMilliseconds(30));
        await Assert.ThrowsAsync<TimeoutException>(() => useCase.CreateAsync(new(1), "new", default));
        Assert.True(provider.Token.IsCancellationRequested);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => useCase.CreateAsync(new(1), "new", new(true)));
        Assert.Equal(1, provider.Calls);
    }

    [Theory]
    [InlineData(2, 20, 10)]
    [InlineData(1, 20, 11)]
    [InlineData(1, 10, 10)]
    [InlineData(1, null, 10)]
    public async Task InvalidReturnedOwnerParentOrIdentityCannotBeApplied(int employee, int? id, int? parent)
    {
        var provider = new Creator { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        provider.Completion.SetResult(new(new(employee, id), parent, "bad", 1));
        await Assert.ThrowsAsync<InvalidDataException>(() => UseCase(provider).CreateAsync(new(1, 10), "new", default));
    }

    [Fact]
    public async Task ControllerCreatesAtCapturedParentSelectsNewChildAndRetainsItAfterRefresh()
    {
        var simulator = new SimulatedArchiveReader();
        await using var archive = new ArchiveViewModel(new(simulator, NullLogger<ArchiveBrowser>.Instance));
        await using var controller = new FolderController(archive, new(simulator, NullLogger<FolderRenamer>.Instance), UseCase(simulator));
        await archive.RefreshAsync(); Assert.True(controller.CanCreate); Assert.False(controller.CanRename);
        var parent = archive.Folders[0].Children[0]; await archive.SelectFolderAsync(parent);
        var edit = controller.BeginCreate(); Assert.False(controller.CanCreate); Assert.False(controller.CanRename);
        Assert.Throws<InvalidOperationException>(() => controller.BeginCreate());
        await archive.SelectFolderAsync(archive.Folders[0]); await archive.ChangePageAsync(1); await archive.SelectDocumentAsync(archive.Documents[0]);
        Assert.NotNull(archive.Details); Assert.Equal(100, archive.Offset);
        await edit.SaveAsync("  Дочерняя  "); await controller.CompleteAsync(edit);
        var child = Assert.Single(parent.Children);
        Assert.Same(child, archive.SelectedFolder); Assert.True(child.IsSelected); Assert.True(parent.IsExpanded);
        Assert.Empty(archive.Documents); Assert.Null(archive.Details); Assert.Null(archive.SelectedDocument); Assert.Equal(0, archive.Offset);
        Assert.True(controller.CanCreate); Assert.True(controller.CanRename);
        await controller.CompleteAsync(edit); Assert.Single(parent.Children); // Duplicate close is harmless.
        var key = child.Key; await archive.RefreshAsync(); Assert.Equal(key, archive.SelectedFolder!.Key); Assert.True(archive.SelectedFolder.IsSelected);
        Assert.True(archive.Folders[0].Children[0].IsExpanded);
        Assert.Null(await simulator.CreateAsync(new(2), "forbidden", default));
        Assert.Null(await simulator.CreateAsync(new(1, 999), "missing", default));
        var duplicate = await simulator.CreateAsync(parent.Key, child.Name, default);
        Assert.NotEqual(child.Key, duplicate!.Key); Assert.Equal(child.Key.FolderId, (await simulator.RenameAsync(child.Key, "renamed", default))!.Key.FolderId);
        Assert.Equal(parent.Key.FolderId, (await simulator.GetWorkspaceAsync(default)).Folders.Single(x => x.Key == child.Key).ParentId);
    }

    [Fact]
    public async Task ControllerRefreshesAfterLostCommitResponseWithoutRetryingCreation()
    {
        var simulator = new SimulatedArchiveReader(); var provider = new LostResponseCreator(simulator);
        await using var archive = new ArchiveViewModel(new(simulator, NullLogger<ArchiveBrowser>.Instance));
        await using var controller = new FolderController(archive, null, UseCase(provider));
        await archive.RefreshAsync(); var editor = controller.BeginCreate();
        await editor.SaveAsync("committed"); Assert.True(editor.RequiresRefresh); Assert.Null(editor.SavedFolder);
        await editor.SaveAsync("retry"); Assert.Equal(1, provider.Calls);
        await controller.CompleteAsync(editor);
        Assert.Equal(3, archive.Folders[0].Children.Count);
        Assert.Single(archive.Folders[0].Children, x => x.Name == "committed"); Assert.True(controller.CanCreate);
    }

    [Fact]
    public async Task ControllerShutdownCancelsEditorAndNeverAppliesResultsToClosingArchive()
    {
        var simulator = new SimulatedArchiveReader(); var provider = new Creator { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var archive = new ArchiveViewModel(new(simulator, NullLogger<ArchiveBrowser>.Instance));
        var controller = new FolderController(archive, null, UseCase(provider)); await archive.RefreshAsync();
        var edit = controller.BeginCreate(); var save = edit.SaveAsync("new"); var close = controller.DisposeAsync().AsTask();
        Assert.True(provider.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        provider.Completion.SetResult(new(new(1, 20), null, "new", 3));
        await save; await close; await controller.CompleteAsync(edit);
        Assert.Equal(2, archive.Folders[0].Children.Count); Assert.Null(controller.ActiveEditor); Assert.False(controller.CanCreate);
    }

    private static FolderCreator UseCase(IFolderCreator provider) => new(provider, NullLogger<FolderCreator>.Instance);
    private sealed class LostResponseCreator(SimulatedArchiveReader simulator) : IFolderCreator
    {
        internal int Calls;
        public async Task<WorkFolder?> CreateAsync(WorkFolderKey parent, string name, CancellationToken token)
        {
            Calls++; await simulator.CreateAsync(parent, name, token);
            throw new FolderWriteException("lost-commit-response");
        }
    }
    private sealed class Creator : IFolderCreator
    {
        internal int Calls; internal WorkFolderKey? Parent; internal CancellationToken Token;
        internal TaskCompletionSource<WorkFolder?>? Completion; internal Exception? Failure; internal bool Unavailable, WaitForCancellation;
        public async Task<WorkFolder?> CreateAsync(WorkFolderKey parent, string name, CancellationToken cancellationToken)
        {
            Calls++; Parent = parent; Token = cancellationToken;
            if (Failure is not null) throw Failure;
            if (WaitForCancellation) await Task.Delay(Timeout.Infinite, cancellationToken);
            return Unavailable ? null : Completion is null ? new(new(parent.EmployeeId, 20), parent.FolderId, name, 3) : await Completion.Task;
        }
    }
}
