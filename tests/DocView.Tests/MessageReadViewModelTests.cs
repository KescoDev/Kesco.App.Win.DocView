using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Owned mutation queues, virtual-clock automatic deadlines and identity-preserving reconciliation without WPF.</summary>
public sealed class MessageReadViewModelTests
{
    private static WorkDocument Document(int id, bool read = false) => new(id, id, "type", "title", "", null, "", null, read, null, "");
    private static MessageReadService Service(IMessageReadStore store) => new(store, NullLogger<MessageReadService>.Instance);
    private static WorkHistoryViewModel History(MessageReadService service) => new(new(new(new SimulatedArchiveReader(), NullLogger<WorkBatchService>.Instance), messages: service));
    private sealed class Store : IMessageReadStore
    {
        internal int Delay = 5000;
        internal List<int> Marked = [];
        internal TaskCompletionSource<MessageReadReceipt?>? Completion;
        internal TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationToken Token;
        internal bool Fail;
        internal TaskCompletionSource<MessageReadOptions>? OptionsCompletion;
        public Task<IReadOnlyList<int>> GetEmployeesAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<int>>([1]);
        public Task<MessageReadOptions> GetOptionsAsync(CancellationToken token) => OptionsCompletion?.Task ?? Task.FromResult(new MessageReadOptions(Delay));
        public Task<MessageReadReceipt?> MarkAsync(int employee, int document, bool read, CancellationToken token)
        { Marked.Add(document); Token = token; Entered.TrySetResult(); if (Fail) throw new DocumentWorkException("private"); return Completion?.Task ?? Task.FromResult<MessageReadReceipt?>(new(employee, document, 10, 20, read)); }
        public Task<bool> ReplayAsync(MessageReadReceipt receipt, bool read, CancellationToken token) => Task.FromResult(true);
    }
    [Fact]
    public async Task ManualQueueSharesAcceptedTaskAndShutdownRetainsLateConfirmedHistory()
    {
        var store = new Store { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) }; var service = Service(store);
        await using var history = History(service); int reconciliations = 0;
        var controller = new MessageReadViewModel(service, history, () => { reconciliations++; return Task.CompletedTask; });
        var first = controller.MarkAsync([Document(1)]); Assert.Same(first, controller.MarkAsync([Document(2)])); await store.Entered.Task;
        var close = controller.DisposeAsync().AsTask(); Assert.True(store.Token.IsCancellationRequested); Assert.False(close.IsCompleted);
        store.Completion.SetResult(new(1, 1, 10, 20, true)); await first; await close;
        Assert.Single(history.Undo); Assert.Equal(0, reconciliations); Assert.Single(store.Marked);
    }
    [Fact]
    public async Task CapturedPreComposeMarkCancelsBeforeOwnerJoinAndKeepsLateConfirmedReceipt()
    {
        var store = new Store { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var service = Service(store); await using var history = History(service);
        await using var controller = new MessageReadViewModel(service, history, () => Task.CompletedTask);
        int[] ids = [1, 2]; var accepted = controller.MarkCapturedIdsAsync(ids); ids[0] = 99;
        await store.Entered.Task; controller.CancelPendingWrites(); Assert.True(store.Token.IsCancellationRequested);
        Assert.False(accepted.IsCompleted); store.Completion.SetResult(new(1, 1, 10, 20, true)); await accepted;
        Assert.Equal(new[] { 1 }, store.Marked); Assert.Single(history.Undo); Assert.False(controller.IsBusy);
        await Assert.ThrowsAsync<ArgumentException>(() => controller.MarkCapturedIdsAsync([1, 1]));
    }
    [Fact]
    public async Task UnknownOutcomeRequiresExplicitRefreshAndSpaceNeverUnreads()
    {
        var store = new Store { Fail = true }; var service = Service(store); await using var history = History(service); int reconciled = 0;
        await using var controller = new MessageReadViewModel(service, history, () => { reconciled++; return Task.CompletedTask; });
        await controller.MarkAsync([Document(1, true)], readOnly: true); Assert.Empty(store.Marked);
        await controller.MarkAsync([Document(1)]); Assert.True(controller.RequiresRefresh); Assert.DoesNotContain("private", controller.Status);
        store.Fail = false; await controller.MarkAsync([Document(1)]); Assert.Single(store.Marked);
        controller.Reconciled(); await controller.MarkAsync([Document(1)]); Assert.Equal(2, store.Marked.Count); Assert.Equal(2, reconciled);
    }
    [Fact]
    public async Task LatestSelectionCancelsOldDeadlineAndNoPeriodicReadOccurs()
    {
        var clock = new ManualClock(); var store = new Store(); var service = Service(store); await using var history = History(service);
        var reconciled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var controller = new MessageReadViewModel(service, history, () => { reconciled.TrySetResult(); return Task.CompletedTask; }, clock);
        await controller.InitializeAsync(); controller.ArmAutomatic(1, true); await clock.TimerCreated(1);
        clock.Advance(2000); controller.ArmAutomatic(2, true); await clock.TimerCreated(2);
        clock.Advance(3000); Assert.Empty(store.Marked); clock.Advance(2000); await reconciled.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[] { 2 }, store.Marked); clock.Advance(20000); Assert.Single(store.Marked); Assert.Equal(2, clock.Created);
    }
    [Theory]
    [InlineData("clear")]
    [InlineData("suspend")]
    [InlineData("close")]
    public async Task NavigationEditorOrShutdownInvalidatesPendingAutomaticMark(string action)
    {
        var clock = new ManualClock(); var store = new Store(); var service = Service(store); await using var history = History(service);
        await using var controller = new MessageReadViewModel(service, history, () => Task.CompletedTask, clock);
        await controller.InitializeAsync(); controller.ArmAutomatic(1, true); await clock.TimerCreated(1);
        if (action == "clear") controller.CancelAutomatic(); else if (action == "suspend") controller.SetSuspended(true); else await controller.DisposeAsync();
        clock.Advance(6000); await controller.DisposeAsync(); Assert.Empty(store.Marked);
    }
    [Fact]
    public async Task DisabledOrAlreadyReadSelectionDoesNotAllocateDelay()
    {
        var clock = new ManualClock(); var store = new Store { Delay = 0 }; var service = Service(store); await using var history = History(service);
        await using var controller = new MessageReadViewModel(service, history, () => Task.CompletedTask, clock);
        await controller.InitializeAsync(); controller.ArmAutomatic(1, true); controller.ArmAutomatic(2, false);
        Assert.Equal(0, clock.Created); Assert.Empty(store.Marked);
    }
    [Fact]
    public async Task ReconciliationPreservesCurrentSelectionAndDoesNotRearmExplicitUnread()
    {
        var sim = new SimulatedArchiveReader(); var service = Service(sim); await using var history = History(service);
        ArchiveViewModel? model = null; var controller = new MessageReadViewModel(service, history, () => model!.ReconcileReadAsync());
        await using var owned = model = new(new(sim, NullLogger<ArchiveBrowser>.Instance), readMarks: controller);
        await model.RefreshAsync(); await model.SelectDocumentsAsync(model.Documents.Take(2).ToArray());
        var selected = model.SelectedWorkItemIds.ToArray(); await controller.MarkAsync(model.Documents.Take(2).ToArray());
        Assert.Equal(selected, model.SelectedWorkItemIds); Assert.All(model.Documents.Take(2), d => Assert.True(d.IsRead));
        Assert.Equal(41, model.Folders[0].Counter!.Unread);
        await model.SelectDocumentsAsync([model.Documents[0]]); int id = model.SelectedDocument!.DocumentId;
        await controller.MarkAsync([model.SelectedDocument]); Assert.Equal(id, model.SelectedDocument!.DocumentId); Assert.False(model.SelectedDocument.IsRead);
        Assert.Equal(42, model.Folders[0].Counter!.Unread); await history.ReplayAsync(false); Assert.Single(history.Redo);
    }
    [Fact]
    public async Task ReadReconciliationRemovesRevokedEmployeeInsteadOfKeepingGhostNavigation()
    {
        var sim = new SimulatedSubstitutionArchive(new());
        await using var model = new ArchiveViewModel(new(sim, NullLogger<ArchiveBrowser>.Instance));
        await model.RefreshAsync(); await model.SelectFolderAsync(model.Folders.Single(f => f.Key.EmployeeId == 2));
        await model.SelectDocumentsAsync([model.Documents[0]]); sim.Granted = false; await model.ReconcileReadAsync();
        Assert.Equal(1, Assert.Single(model.Folders).Key.EmployeeId); Assert.Equal(1, model.SelectedFolder!.Key.EmployeeId);
        Assert.Null(model.SelectedDocument); Assert.Null(model.Details);
    }
    [Fact]
    public async Task Confirmed_preferences_cancel_old_wait_without_cancelling_an_accepted_write()
    {
        var clock = new ManualClock(); var store = new Store(); var service = Service(store); await using var history = History(service);
        await using var controller = new MessageReadViewModel(service, history, () => Task.CompletedTask, clock);
        await controller.InitializeAsync(); controller.ArmAutomatic(1, true); await clock.TimerCreated(1);
        controller.ApplyPreferences(new(0)); clock.Advance(6000); Assert.Empty(store.Marked);
        store.Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var writing = controller.MarkAsync([Document(2)]); await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        controller.ApplyPreferences(new(7000)); Assert.False(store.Token.IsCancellationRequested); Assert.False(writing.IsCompleted);
        store.Completion.SetResult(new(1, 2, 10, 20, true)); await writing;
        Assert.Single(history.Undo); Assert.Equal(new[] { 2 }, store.Marked);
    }
    [Fact]
    public async Task A_late_startup_read_cannot_overwrite_newer_confirmed_disabled_automatic_reading()
    {
        var clock = new ManualClock(); var store = new Store { OptionsCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var service = Service(store); await using var history = History(service);
        await using var controller = new MessageReadViewModel(service, history, () => Task.CompletedTask, clock);
        var loading = controller.InitializeAsync(); controller.ApplyPreferences(new(0));
        store.OptionsCompletion.SetResult(new(5000)); await loading; controller.ArmAutomatic(1, true);
        Assert.Equal(0, clock.Created); Assert.Empty(store.Marked);
    }
    /// <summary>Test-only single-shot clock; timer registrations are observable events, so tests never sleep or poll.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private readonly object sync = new(); private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private readonly List<Timer> timers = []; private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Created { get; private set; }
        public override DateTimeOffset GetUtcNow() { lock (sync) return now; }
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (sync)
            {
                Assert.Equal(Timeout.InfiniteTimeSpan, period); var timer = new Timer(callback, state, now + dueTime); timers.Add(timer); Created++;
                var previous = changed; changed = new(TaskCreationOptions.RunContinuationsAsynchronously); previous.TrySetResult(); return timer;
            }
        }
        internal async Task TimerCreated(int count)
        { while (true) { Task next; lock (sync) { if (Created >= count) return; next = changed.Task; } await next.WaitAsync(TimeSpan.FromSeconds(3)); } }
        internal void Advance(int milliseconds)
        { Timer[] due; lock (sync) { now = now.AddMilliseconds(milliseconds); due = timers.Where(t => !t.Disposed && t.Due <= now).ToArray(); } foreach (var timer in due) timer.Fire(); }
        private sealed class Timer(TimerCallback callback, object? state, DateTimeOffset due) : ITimer
        {
            internal DateTimeOffset Due => due; internal bool Disposed { get; private set; }
            internal void Fire() { if (Disposed) return; Disposed = true; callback(state); }
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
            public void Dispose() => Disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}

