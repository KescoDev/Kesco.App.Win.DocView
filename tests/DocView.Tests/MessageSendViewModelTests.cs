using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Composer queue/draft contracts and approved empty/missing-recipient protection without WPF or external delivery.</summary>
public sealed class MessageSendViewModelTests
{
    [Fact]
    public async Task ConfirmedSendAdvancesByCapturedIdentityButDoesNotStealChangedNavigation()
    {
        var owner = new SimulatedArchiveReader(); await using var model = new ArchiveViewModel(new(owner, NullLogger<ArchiveBrowser>.Instance));
        await model.RefreshAsync(); await model.SelectDocumentsAsync([model.Documents[0]]);
        await model.ReconcileSendAsync(new(1), 1001, 1002, true); Assert.Equal(1002, model.SelectedDocument!.DocumentId);
        await model.ReconcileSendAsync(new(1), 1002, 1003, false); Assert.Equal(1002, model.SelectedDocument!.DocumentId);
        await model.SelectDocumentsAsync([model.Documents[3]]);
        await model.ReconcileSendAsync(new(1), 1002, 1003, true); Assert.Equal(1004, model.SelectedDocument!.DocumentId);
        await model.ReconcileSendAsync(new(1), 1004, 9999, true); Assert.Null(model.SelectedDocument); Assert.Empty(model.SelectedWorkItemIds);
    }
    [Fact]
    public async Task SubscribersAreUncheckedNonremovableAndCheckAllExcludesSelf()
    {
        var owner = new SimulatedArchiveReader(); var work = new SimulatedSubstitutionArchive(owner); var store = new SimulatedMessageSendStore(work, owner);
        await using var controller = Controller(store, work, [1001]); await controller.LoadAsync();
        Assert.Equal(1, controller.CurrentEmployeeId); Assert.Equal(2, controller.Recipients.Count); Assert.All(controller.Recipients, r => Assert.False(r.Common));
        controller.Remove(1); Assert.Equal(2, controller.Recipients.Count); controller.CheckAll(true);
        Assert.False(controller.Recipients.Single(x => x.Id == 1).Common); Assert.True(controller.Recipients.Single(x => x.Id == 2).Common);
        await controller.AddListAsync(1); Assert.Equal(3, controller.Recipients.Count); await controller.AddListAsync(1); Assert.Equal(3, controller.Recipients.Count);
        controller.Remove(3); Assert.Equal(2, controller.Recipients.Count);
    }
    [Fact]
    public async Task EmptySendDoesNotRemoveWorkAndMissingRecipientRefusesWholeMessageThenAllowsCorrection()
    {
        var owner = new SimulatedArchiveReader(); var store = new SimulatedMessageSendStore(owner, owner) { MissingEmployeeId = 3 };
        await using var controller = Controller(store, owner, [1002]); await controller.LoadAsync(); await controller.AddListAsync(1);
        controller.CommonText = " \t"; await controller.SendAsync(true); Assert.Null(controller.Result); Assert.False(controller.RequiresOwnerRefresh);
        controller.CommonText = "body"; await controller.SendAsync(true); Assert.Equal(MessageSendStatus.Unavailable, controller.Result!.Status);
        Assert.Empty(controller.Result.Prepared); Assert.True(controller.CanEdit); Assert.Equal(2, (await owner.ReadAsync(1002, 1, default))!.Placements.Count);
        controller.Remove(3); await controller.SendAsync(true); Assert.Equal(MessageSendStatus.Completed, controller.Result.Status);
        Assert.Empty((await owner.ReadAsync(1002, 1, default))!.Placements); Assert.False(controller.CanEdit);
    }
    [Fact]
    public async Task PersonalAndCommonSendOnceAndFollowupClickNeverDuplicates()
    {
        var owner = new SimulatedArchiveReader(); var store = new SimulatedMessageSendStore(owner, owner);
        await using var controller = Controller(store, owner, [1002]); await controller.LoadAsync(); await controller.AddListAsync(1);
        controller.CommonText = "common"; controller.Recipients.Single(r => r.Id == 2).PersonalText = "personal";
        await controller.SendAsync(false); Assert.Equal(2, controller.Result!.Prepared.Count); Assert.Equal(2, controller.Result.Dispatched);
        var result = controller.Result; await controller.SendAsync(true); Assert.Same(result, controller.Result);
        var messages = (await owner.ReadAsync(new(1), 1002, new(), default))!.Items;
        Assert.Equal(new[] { "common", "personal" }, messages.Take(2).Select(m => m.Body)); Assert.Equal(2, (await owner.ReadAsync(1002, 1, default))!.Placements.Count);
    }
    [Fact]
    public async Task DuplicateCommandsShareTaskAndClosingObservesLatePrepareCommit()
    {
        var owner = new SimulatedArchiveReader(); var prepare = new Pending(); var reader = new SimulatedMessageSendStore(owner, owner);
        var sender = new MessageSendService(prepare, new(owner, NullLogger<WorkBatchService>.Instance), NullLogger<MessageSendService>.Instance);
        var controller = new MessageSendViewModel(new(1), [1002], new(reader), sender, Mailing()); await controller.LoadAsync(); await controller.AddListAsync(1); controller.CommonText = "body";
        var send = controller.SendAsync(false); Assert.Same(send, controller.SendAsync(false)); await prepare.Entered.Task;
        var close = controller.DisposeAsync().AsTask(); Assert.False(close.IsCompleted); Assert.True(prepare.Token.IsCancellationRequested);
        prepare.Completion.SetResult(new(77, 1002)); await send; await close;
        Assert.Single(controller.Result!.Prepared); Assert.Equal(MessageSendStatus.Cancelled, controller.Result.Status); Assert.True(controller.RequiresReconciliation); Assert.Equal(0, prepare.Dispatches);
    }
    private static MailingListService Mailing() => new(new SimulatedMailingListStore(), NullLogger<MailingListService>.Instance);
    private static MessageSendViewModel Controller(SimulatedMessageSendStore store, IWorkBatchStore work, int[] docs) => new(new(1), docs, new(store),
        new(store, new(work, NullLogger<WorkBatchService>.Instance), NullLogger<MessageSendService>.Instance), Mailing());
    private sealed class Pending : IMessageSendStore
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<MessageQueuedReceipt?> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationToken Token; internal int Dispatches;
        public Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message, CancellationToken token) { Token = token; Entered.TrySetResult(); return Completion.Task; }
        public Task<bool> DispatchAsync(MessageQueuedReceipt receipt, CancellationToken token) { Dispatches++; return Task.FromResult(true); }
    }
}
