using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Editor preparation/navigation contracts reusable without launching WPF.</summary>
public sealed class ArchiveInteractionTests
{
    [Fact]
    public async Task PreparingSendReadsUnreadSelectionAndCapturesSuccessorBeforeRowsAreReplaced()
    {
        var store = new SimulatedArchiveReader();
        var read = new MessageReadService(store, NullLogger<MessageReadService>.Instance);
        await using var history = new WorkHistoryController(new(new(store, NullLogger<WorkBatchService>.Instance), messages: read));
        ArchiveViewModel? archive = null;
        var marks = new MessageReadController(read, history, () => archive!.ReconcileReadAsync());
        await using var owned = archive = new(new(store, NullLogger<ArchiveBrowser>.Instance), readMarks: marks);
        await archive.RefreshAsync();
        var row = archive.Documents.First(d => !d.IsRead);
        await archive.SelectDocumentsAsync([row]);
        int index = archive.Documents.ToList().IndexOf(row);
        int successor = archive.Documents[index + 1].DocumentId;
        var context = await new ArchiveInteractionController(archive).PrepareSendAsync([row]);
        Assert.Equal(archive.SelectedFolder!.Key, context.Source);
        Assert.Equal([row.DocumentId], context.Documents);
        Assert.Equal(successor, context.NextDocumentId);
        Assert.True(archive.Documents.Single(d => d.DocumentId == row.DocumentId).IsRead);
        Assert.NotEmpty(history.Undo);
    }

    [Fact]
    public async Task BatchHasNoSuccessorAndStaleRowsCannotRedirectTheComposer()
    {
        await using var archive = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        await archive.RefreshAsync();
        var controller = new ArchiveInteractionController(archive);
        var old = archive.Documents.Take(2).ToArray();
        Assert.Null((await controller.PrepareSendAsync(old)).NextDocumentId);
        await archive.ChangePageAsync(1);
        await Assert.ThrowsAsync<ArgumentException>(() => controller.PrepareSendAsync(old));
    }

    [Theory]
    [InlineData(MessageSendStatus.Completed, true, false, true)]
    [InlineData(MessageSendStatus.Completed, false, false, false)]
    [InlineData(MessageSendStatus.Completed, true, true, false)]
    [InlineData(MessageSendStatus.Failed, true, false, false)]
    [InlineData(MessageSendStatus.Cancelled, true, false, false)]
    [InlineData(MessageSendStatus.TimedOut, true, false, false)]
    [InlineData(MessageSendStatus.Unavailable, true, false, false)]
    public void OnlyConfirmedSendWithoutRemovalHonorsAdvancePreference(MessageSendStatus status, bool preference, bool removed, bool expected)
    {
        var result = new MessageSendResult(status, [], 0, removed ? new(0, 1, 0) : null, Guid.NewGuid());
        Assert.Equal(expected, ArchiveInteractionController.ShouldAdvance(result, preference));
        Assert.False(ArchiveInteractionController.ShouldAdvance(null, true));
    }
}
