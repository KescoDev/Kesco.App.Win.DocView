using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class NotificationCoordinatorTests
{
    [Fact]
    public async Task ExternalLifetimeCancelsChildSlotAndRejectsLateProviderResult()
    {
        await using var slot = new LatestOperation(); using var lifetime = new CancellationTokenSource();
        var entered = Signal(); var release = Signal(); bool applied = false, failed = false; CancellationToken providerToken = default;
        var running = slot.RunAsync(async token => { providerToken = token; entered.SetResult(); await release.Task; return 42; },
            _ => applied = true, _ => failed = true, _ => { }, lifetime.Token);
        await entered.Task; lifetime.Cancel(); Assert.True(providerToken.IsCancellationRequested);
        release.SetResult(); await running; Assert.False(applied); Assert.False(failed);
    }

    [Fact]
    public async Task ApprovedTimerRunsOnlyWhileEnabledAndResumesWithFullReconciliation()
    {
        var clock = new ManualClock(); var completed = Channel.CreateUnbounded<NotificationBatch>();
        await using var controller = new NotificationCoordinator((batch, _) => { completed.Writer.TryWrite(batch); return Task.CompletedTask; }, NullLogger<NotificationQueue>.Instance, clock);
        Assert.Equal(Timeout.InfiniteTimeSpan, clock.Timer!.Due);
        controller.SetEnabled(true); Assert.True((await Next(completed)).RequiresReconciliation);
        Assert.Equal(TimeSpan.FromSeconds(60), clock.Timer.Due); Assert.Equal(TimeSpan.FromSeconds(60), clock.Timer.Period);
        clock.Timer.Fire(); Assert.True((await Next(completed)).RequiresReconciliation);
        controller.SetEnabled(false); Assert.Equal(Timeout.InfiniteTimeSpan, clock.Timer.Due);
        controller.Publish(new(DatabaseNotificationKind.WorkRefresh)); clock.Timer.Fire(); Assert.False(completed.Reader.TryRead(out _));
        controller.SetEnabled(true); Assert.True((await Next(completed)).RequiresReconciliation);
        controller.SetEnabled(true); Assert.False(completed.Reader.TryRead(out _));
        await controller.DisposeAsync(); Assert.True(clock.Timer.Disposed); Assert.False(controller.RequestReconciliation());
    }

    [Fact]
    public async Task DeactivationCancelsActiveRefreshAndNewActivationNeverOverlapsIt()
    {
        var clock = new ManualClock(); var entered = Signal(); var release = Signal(); var recovered = Signal();
        CancellationToken firstToken = default; int running = 0, maximum = 0, calls = 0;
        await using var controller = new NotificationCoordinator(async (_, token) =>
        {
            maximum = Math.Max(maximum, Interlocked.Increment(ref running));
            try
            {
                if (Interlocked.Increment(ref calls) == 1) { firstToken = token; entered.SetResult(); await release.Task; }
                else recovered.TrySetResult();
            }
            finally { Interlocked.Decrement(ref running); }
        }, NullLogger<NotificationQueue>.Instance, clock);
        controller.SetEnabled(true); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        controller.SetEnabled(false); Assert.True(firstToken.IsCancellationRequested);
        controller.SetEnabled(true); for (int i = 0; i < 1000; i++) clock.Timer!.Fire();
        Assert.Equal(1, calls); release.SetResult(); await recovered.Task.WaitAsync(TimeSpan.FromSeconds(5)); Assert.Equal(1, maximum);
    }

    [Fact]
    public async Task Own_refresh_busy_reports_do_not_cancel_and_reenqueue_the_same_reconciliation()
    {
        var completed = Signal(); var release = Signal(); var clock = new ManualClock(); int calls = 0;
        NotificationCoordinator? owner = null;
        await using var controller = new NotificationCoordinator(async (_, token) =>
        {
            Interlocked.Increment(ref calls);
            owner!.SetAvailability(true, true);
            Assert.False(token.IsCancellationRequested);
            owner.SetAvailability(true, false);
            await release.Task;
            completed.TrySetResult();
        }, NullLogger<NotificationQueue>.Instance, clock);
        owner = controller; controller.SetAvailability(true, false);
        release.SetResult(); await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        controller.SetAvailability(true, false); Assert.Equal(1, Volatile.Read(ref calls));
    }

    [Fact]
    public async Task Busy_navigation_reconciles_only_when_an_actual_event_was_deferred()
    {
        var completed = Channel.CreateUnbounded<NotificationBatch>(); var clock = new ManualClock();
        await using var controller = new NotificationCoordinator((batch, _) => { completed.Writer.TryWrite(batch); return Task.CompletedTask; }, NullLogger<NotificationQueue>.Instance, clock);
        controller.SetAvailability(true, false); await Next(completed);
        controller.SetAvailability(true, true); controller.SetAvailability(true, false);
        Assert.False(completed.Reader.TryRead(out _));
        controller.SetAvailability(true, true); controller.Publish(new(DatabaseNotificationKind.WorkRefresh));
        Assert.False(completed.Reader.TryRead(out _));
        controller.SetAvailability(true, false); Assert.True((await Next(completed)).RequiresReconciliation);
    }

    [Fact]
    public async Task ExternalRenamePreservesSelectedDocumentPageExpansionAndReadState()
    {
        var reader = new SimulatedArchiveReader(); await using var model = Model(reader);
        await model.RefreshAsync(); await model.ChangePageAsync(1);
        var row = model.Documents[2]; await model.SelectDocumentsAsync([row]);
        var root = model.Folders[0]; root.IsExpanded = false;
        await reader.RenameAsync(new(1, 11), "external", default);
        await model.ReconcileExternalAsync(new([], true), default);
        Assert.Same(root, model.Folders[0]); Assert.False(root.IsExpanded); Assert.Equal(100, model.Offset);
        Assert.Equal(row.WorkItemId, model.SelectedDocument!.WorkItemId); Assert.Equal(row.IsRead, model.SelectedDocument.IsRead);
        Assert.Equal([row.WorkItemId], model.SelectedWorkItemIds); Assert.Equal(row.DocumentId, model.Details!.DocumentId);
        Assert.Equal("external", root.Children.Single(f => f.Key.FolderId == 11).Name);
    }

    [Fact]
    public async Task AddedFolderRebuildsTreeButPreservesSelectionAndExpansion()
    {
        var inner = new SimulatedArchiveReader(); var reader = new ControlledReader(inner); await using var model = Model(reader);
        await model.RefreshAsync(); await model.SelectDocumentsAsync([model.Documents[0]]); int id = model.SelectedDocument!.DocumentId;
        model.Folders[0].IsExpanded = false; reader.AddFolder = true;
        await model.ReconcileExternalAsync(new([], true), default);
        Assert.False(model.Folders[0].IsExpanded); Assert.Equal(id, model.SelectedDocument!.DocumentId);
        Assert.Equal(1, model.SelectedFolder!.Key.EmployeeId); Assert.True(model.SelectedFolder.IsSelected);
        Assert.Contains(model.Folders[0].Children, f => f.Key.FolderId == 999);
    }

    [Fact]
    public async Task RevokedWorkspaceClearsAllFormerDocumentState()
    {
        var reader = new ControlledReader(new()); await using var model = Model(reader);
        await model.RefreshAsync(); await model.SelectDocumentsAsync([model.Documents[0]]);
        reader.Revoked = true; await model.ReconcileExternalAsync(new([], true), default);
        Assert.Empty(model.Folders); Assert.Empty(model.Documents); Assert.Null(model.SelectedDocument); Assert.Null(model.Details);
        Assert.Empty(model.SelectedWorkItemIds); Assert.Null(model.SelectedFolder);
    }

    [Fact]
    public async Task LateExternalSnapshotCannotReplaceNewUserNavigation()
    {
        var reader = new ControlledReader(new()); await using var model = Model(reader); await model.RefreshAsync();
        reader.Gated = true; var refreshing = model.ReconcileExternalAsync(new([], true), default);
        await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var empty = model.Folders[0].Children.Single(f => f.Key.FolderId == 11); await model.SelectFolderAsync(empty);
        reader.Release.SetResult(); await refreshing;
        Assert.Equal(empty.Key, model.SelectedFolder!.Key); Assert.Empty(model.Documents); Assert.Null(model.Details);
    }

    [Fact]
    public async Task DeactivationRejectsCancellationIgnoringSnapshotAtApplyTime()
    {
        var reader = new ControlledReader(new()); await using var model = Model(reader); await model.RefreshAsync();
        var tree = model.Folders; reader.Gated = true; reader.AddFolder = true;
        using var cancel = new CancellationTokenSource(); var refreshing = model.ReconcileExternalAsync(new([], true), cancel.Token);
        await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); cancel.Cancel(); reader.Release.SetResult(); await refreshing;
        Assert.Same(tree, model.Folders); Assert.DoesNotContain(model.Folders[0].Children, f => f.Key.FolderId == 999);
    }

    [Fact]
    public async Task ExternalRefreshPreservesMessagePageAndDoesNotMarkRead()
    {
        var reader = new SimulatedArchiveReader(); var messages = new MessageViewModel(new(reader, NullLogger<MessageBrowser>.Instance));
        await using var model = new ArchiveViewModel(new(reader, NullLogger<ArchiveBrowser>.Instance), messages: messages);
        await model.RefreshAsync(); await model.SelectDocumentsAsync([model.Documents[0]]); await messages.ChangePageAsync(1);
        var ids = messages.Items.Select(m => m.Id).ToArray();
        await model.ReconcileExternalAsync(new([], true), default);
        Assert.Equal(100, messages.Offset); Assert.Equal(ids, messages.Items.Select(m => m.Id)); Assert.False(model.SelectedDocument!.IsRead);
    }

    private static ArchiveViewModel Model(IArchiveReader reader) => new(new(reader, NullLogger<ArchiveBrowser>.Instance));
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static async Task<NotificationBatch> Next(Channel<NotificationBatch> channel) => await channel.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    private sealed class ControlledReader(SimulatedArchiveReader inner) : IArchiveReader
    {
        internal bool AddFolder, Revoked, Gated;
        internal TaskCompletionSource Entered = Signal(), Release = Signal();
        public async Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken token)
        {
            var result = await inner.GetWorkspaceAsync(token);
            if (Gated) { Entered.TrySetResult(); await Release.Task; }
            if (Revoked) return new([], []);
            return AddFolder ? result with { Folders = [.. result.Folders, new(new(1, 999), null, "new", 999)] } : result;
        }
        public Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken token) => inner.GetDocumentsAsync(folder, page, token);
        public Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int id, CancellationToken token) => inner.GetDocumentAsync(folder, id, token);
    }
    private sealed class ManualClock : TimeProvider
    {
        internal ManualTimer? Timer;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => Timer = new(callback, state, dueTime, period);
    }
    private sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period) : ITimer
    {
        internal TimeSpan Due = due, Period = period; internal bool Disposed;
        internal void Fire() { if (!Disposed && Due != Timeout.InfiniteTimeSpan) callback(state); }
        public bool Change(TimeSpan dueTime, TimeSpan periodTime) { Due = dueTime; Period = periodTime; return !Disposed; }
        public void Dispose() => Disposed = true;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
