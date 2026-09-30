using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class FolderRenameTests
{
    [Theory]
    [InlineData("  Договор\tы\r\n ", "Договоры")]
    [InlineData(" два  слова ", "два  слова")]
    public void NormalizationPreservesLegacyControlRemovalAndInternalSpaces(string input, string expected)
        => Assert.Equal(expected, FolderName.ForRename(input));

    [Fact]
    public void RenameRetainsFirstFiftyCharactersAndRejectsBlank()
    {
        Assert.Equal(new string('я', 50), FolderName.ForRename(new string('я', 70)));
        Assert.Throws<ArgumentException>(() => FolderName.ForRename(" \r\t\n "));
    }

    [Fact]
    public async Task RootAndBlankAreRejectedBeforeProviderAndLongNameIsNormalizedExactlyOnce()
    {
        var writer = new Writer(); var useCase = UseCase(writer);
        await Assert.ThrowsAsync<ArgumentException>(() => useCase.RenameAsync(new(1), "name", default));
        await Assert.ThrowsAsync<ArgumentException>(() => useCase.RenameAsync(new(1, 10), " ", default));
        Assert.Equal(0, writer.Calls);
        await using var edit = new FolderRenameViewModel(new(new(1, 10), "old", [], true), useCase);
        await edit.SaveAsync(new string('a', 49) + " b");
        Assert.Equal(new string('a', 49) + " ", writer.Name); // Truncation follows trimming, not vice versa.
    }

    [Fact]
    public async Task CapturedTargetAndOneOwnedTaskPreventWrongFolderAndDuplicateWrites()
    {
        var writer = new Writer { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var edit = new FolderRenameViewModel(new(new(1, 10), "old", [], true), UseCase(writer));
        var first = edit.SaveAsync("new"); var duplicate = edit.SaveAsync("other");
        Assert.Same(first, duplicate); Assert.True(edit.IsBusy); Assert.Equal(1, writer.Calls);
        Assert.Equal(new WorkFolderKey(1, 10), writer.Target);
        writer.Completion.SetResult(new(new(1, 10), null, "stored", 1));
        await first; Assert.Equal("stored", edit.SavedFolder!.Name); Assert.False(edit.IsBusy);
    }

    [Fact]
    public async Task UnknownOutcomeRequiresRefreshAndNeverAutomaticallyRetries()
    {
        var writer = new Writer { Failure = new FolderWriteException("opaque") };
        await using var edit = new FolderRenameViewModel(new(new(1, 10), "old", [], true), UseCase(writer));
        await edit.SaveAsync("new"); await edit.SaveAsync("again");
        Assert.True(edit.RequiresRefresh); Assert.Equal(1, writer.Calls); Assert.Contains("opaque", edit.Error);
    }

    [Fact]
    public async Task ClosingCancelsAndWaitsForTheSameSaveEvenWhenAdapterIgnoresCancellation()
    {
        var writer = new Writer { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var edit = new FolderRenameViewModel(new(new(1, 10), "old", [], true), UseCase(writer));
        var save = edit.SaveAsync("new"); var close = edit.DisposeAsync().AsTask(); var closeAgain = edit.DisposeAsync().AsTask();
        Assert.True(writer.Token.IsCancellationRequested); Assert.False(close.IsCompleted); Assert.Same(close, closeAgain);
        writer.Completion.SetResult(new(new(1, 10), null, "committed", 1));
        await save; await close;
        Assert.Equal("committed", edit.SavedFolder!.Name); // Never hide a confirmed commit on a late cancellation.
    }

    [Fact]
    public async Task DeadlineCancelsProviderAndDoesNotPermitBlindRetry()
    {
        var writer = new Writer { WaitForCancellation = true };
        await using var edit = new FolderRenameViewModel(new(new(1, 10), "old", [], true),
            new(writer, NullLogger<FolderRenamer>.Instance, TimeSpan.FromMilliseconds(30)));
        await edit.SaveAsync("new");
        Assert.True(edit.RequiresRefresh); Assert.Contains("истекло", edit.Error); Assert.True(writer.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task UnchangedAndInvalidNamesDoNotWriteAndReadOnlyFoldersCannotOpenEditor()
    {
        var writer = new Writer();
        Assert.Throws<ArgumentException>(() => new FolderRenameViewModel(new(new(2, 10), "old", []), UseCase(writer)));
        Assert.Throws<ArgumentException>(() => new FolderRenameViewModel(new(new(1), "root", [], true), UseCase(writer)));
        await using var edit = new FolderRenameViewModel(new(new(1, 10), "old", [], true), UseCase(writer));
        await edit.SaveAsync(" \t "); Assert.NotEmpty(edit.Error); Assert.False(edit.RequiresRefresh);
        await edit.SaveAsync("old"); Assert.True(edit.Unchanged); Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task SimulatorRetainsRenameAndArchiveAppliesItWithoutLosingSelectionOrMetadata()
    {
        var simulation = new SimulatedArchiveReader();
        await using var archive = new ArchiveViewModel(new(simulation, NullLogger<ArchiveBrowser>.Instance));
        await archive.RefreshAsync();
        var folder = archive.Folders[0].Children[0]; Assert.True(folder.CanRename); Assert.False(archive.Folders[0].CanRename);
        await archive.SelectFolderAsync(folder); await archive.SelectDocumentAsync(archive.Documents[0]);
        var document = archive.SelectedDocument; var details = archive.Details; var rows = archive.Documents;
        var changed = await UseCase(simulation).RenameAsync(folder.Key, "Переименовано", default);
        archive.ApplyRenamedFolder(changed!);
        Assert.Same(folder, archive.SelectedFolder); Assert.Same(document, archive.SelectedDocument);
        Assert.Same(details, archive.Details); Assert.Same(rows, archive.Documents); Assert.Equal("Переименовано", folder.Name);
        Assert.Equal("Переименовано", (await simulation.GetWorkspaceAsync(default)).Folders[0].Name);
        Assert.Null(await simulation.RenameAsync(new(2, 10), "forbidden", default));
        Assert.Null(await simulation.RenameAsync(new(1), "forbidden", default));
    }

    private static FolderRenamer UseCase(IFolderWriter writer) => new(writer, NullLogger<FolderRenamer>.Instance);

    private sealed class Writer : IFolderWriter
    {
        internal int Calls;
        internal string? Name;
        internal WorkFolderKey? Target;
        internal CancellationToken Token;
        internal TaskCompletionSource<WorkFolder?>? Completion;
        internal Exception? Failure;
        internal bool WaitForCancellation;
        public async Task<WorkFolder?> RenameAsync(WorkFolderKey folder, string name, CancellationToken cancellationToken)
        {
            Calls++; Target = folder; Name = name; Token = cancellationToken;
            if (Failure is not null) throw Failure;
            if (WaitForCancellation) await Task.Delay(Timeout.Infinite, cancellationToken);
            return Completion is null ? new(folder, null, name, 1) : await Completion.Task;
        }
    }
}
