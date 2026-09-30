using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Message queue, cancellation and navigation contracts without WPF or SQL.</summary>
public sealed class MessageTests
{
    private static MessageBrowser Browser(IMessageReader reader, TimeSpan? timeout = null) => new(reader, NullLogger<MessageBrowser>.Instance, timeout);
    private static MessagePage Page(int id) => new([new(id, "synthetic", new(2026, 1, 1), 2, "sender", "recipient", false)], false);
    private sealed class Reader(Func<int, PageRequest, CancellationToken, Task<MessagePage?>> read) : IMessageReader
    {
        internal List<int> Calls { get; } = [];
        public Task<MessagePage?> ReadAsync(WorkFolderKey folder, int id, PageRequest page, CancellationToken token)
        { Calls.Add(id); return read(id, page, token); }
    }

    [Fact]
    public async Task QueueRetainsOnlyLatestPendingAndRejectsUncancellableStaleCompletion()
    {
        var release = new TaskCompletionSource<MessagePage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new Reader((id, _, _) => { if (id == 1) { started.SetResult(); return release.Task; } return Task.FromResult<MessagePage?>(Page(id)); });
        await using var controller = new MessageController(Browser(reader));
        var first = controller.SelectAsync(new(1), 1); await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var second = controller.SelectAsync(new(1), 2); var third = controller.SelectAsync(new(1), 3);
        await second.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[] { 1 }, reader.Calls); Assert.Empty(controller.Items); Assert.True(controller.IsBusy);
        release.SetResult(Page(1)); await Task.WhenAll(first, third).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[] { 1, 3 }, reader.Calls); Assert.Equal(3, Assert.Single(controller.Items).Id); Assert.False(controller.IsBusy);
    }

    [Fact]
    public async Task HiddenSelectionDoesNotLoadAndReopeningUsesLastContext()
    {
        var reader = new Reader((id, _, _) => Task.FromResult<MessagePage?>(Page(id)));
        await using var controller = new MessageController(Browser(reader));
        await controller.SetVisibleAsync(false); await controller.SelectAsync(new(1), 7);
        Assert.Empty(reader.Calls); await controller.SetVisibleAsync(true);
        Assert.Equal(7, Assert.Single(controller.Items).Id);
        await controller.SetVisibleAsync(false); Assert.Empty(controller.Items);
        controller.Clear(); await controller.SetVisibleAsync(true); Assert.Single(reader.Calls); Assert.Empty(controller.Items);
    }

    [Fact]
    public async Task PagesRemainBoundedAndSelectionResetsOffset()
    {
        var simulator = new SimulatedArchiveReader(); await using var controller = new MessageController(Browser(simulator));
        await controller.SelectAsync(new(1), 1001); Assert.Equal(100, controller.Items.Count); Assert.True(controller.HasMore);
        int first = controller.Items[0].Id;
        await controller.ChangePageAsync(1); Assert.Equal(25, controller.Items.Count); Assert.Equal(100, controller.Offset); Assert.False(controller.HasMore);
        Assert.DoesNotContain(controller.Items, m => m.Id == first);
        await controller.ChangePageAsync(-1); Assert.Equal(first, controller.Items[0].Id);
        await controller.SelectAsync(new(1), 1002); Assert.Equal(0, controller.Offset); Assert.Equal(3, controller.Items.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureAndDeadlineAreSafeAndRecoverable(bool timeout)
    {
        var reader = new Reader(async (id, _, token) =>
        { if (id == 2) return Page(id); if (timeout) await Task.Delay(Timeout.Infinite, token); throw new InvalidOperationException("secret body"); });
        await using var controller = new MessageController(Browser(reader, TimeSpan.FromMilliseconds(50)));
        await controller.SelectAsync(new(1), 1); Assert.False(controller.IsBusy); Assert.Empty(controller.Items);
        Assert.DoesNotContain("secret", controller.Status); Assert.Contains(timeout ? "истекло" : "Не удалось", controller.Status);
        await controller.SelectAsync(new(1), 2); Assert.Single(controller.Items);
    }

    [Fact]
    public async Task CloseCancelsActiveReadAndCompletesPendingCaller()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new Reader(async (_, _, token) => { started.TrySetResult(); await Task.Delay(Timeout.Infinite, token); return null; });
        var controller = new MessageController(Browser(reader)); var read = controller.SelectAsync(new(1), 1);
        await started.Task; var pending = controller.SelectAsync(new(1), 2);
        await controller.DisposeAsync(); await Task.WhenAll(read, pending).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Empty(controller.Items); Assert.False(controller.IsBusy); await controller.DisposeAsync();
    }

    [Fact]
    public async Task ApplicationRejectsDuplicateOrOversizedPagesAndPreservesCancellation()
    {
        var duplicate = new Reader((_, _, _) => Task.FromResult<MessagePage?>(new([Page(1).Items[0], Page(1).Items[0]], false)));
        await Assert.ThrowsAsync<InvalidDataException>(() => Browser(duplicate).LoadAsync(new(1), 1, new(), default));
        await Assert.ThrowsAsync<InvalidDataException>(() => Browser(duplicate).LoadAsync(new(1), 1, new(size: 1), default));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Browser(duplicate).LoadAsync(new(1), 1, new(), cancellation.Token));
    }

    [Fact]
    public async Task ArchiveClearsMessagesOnFolderAndMultipleSelectionAndPreservesUnreadState()
    {
        var simulator = new SimulatedArchiveReader(); var messages = new MessageController(Browser(simulator));
        await using var model = new ArchiveViewModel(new(simulator, NullLogger<ArchiveBrowser>.Instance), messages: messages);
        await model.RefreshAsync(); var row = model.Documents.First(); Assert.False(row.IsRead);
        await model.SelectDocumentAsync(row); Assert.Equal(100, messages.Items.Count); Assert.False(model.Documents.First().IsRead);
        await model.SelectDocumentAsync(null); Assert.Empty(messages.Items);
        await model.SelectDocumentAsync(row); await model.SelectFolderAsync(model.Folders[0].Children[1]); Assert.Empty(messages.Items);
        Assert.Contains("(42/125)", model.Folders[0].Caption); Assert.Equal("Пустая папка", model.Folders[0].Children[1].Name);
        Assert.Equal("Пустая папка (0)", model.Folders[0].Children[1].Caption);
    }

    [Fact]
    public async Task CounterRefreshReflectsEndWorkWithoutChangingOtherEmployee()
    {
        var simulator = new SimulatedSubstitutionArchive(new());
        await simulator.ApplyBatchAsync(new(2, [1001], [], true, true), default);
        var workspace = await simulator.GetWorkspaceAsync(default); WorkspaceRules.Validate(workspace);
        Assert.Equal(new(new(1), 125, 42), workspace.Counters.Single(c => c.Key == new WorkFolderKey(1)));
        Assert.Equal(new(new(2), 124, 41), workspace.Counters.Single(c => c.Key == new WorkFolderKey(2)));
        Assert.Null(await simulator.ReadAsync(new(2), 1001, new(), default));
    }

    [Theory]
    [InlineData(1, 2, 1)]
    [InlineData(-1, 0, 1)]
    [InlineData(1, 0, 2)]
    public void InvalidCountersCannotEnterNavigation(int total, int unread, int owner)
    {
        var workspace = new ArchiveWorkspace([new(1, "test")], []) { Counters = [new(new(owner), total, unread)] };
        Assert.Throws<InvalidDataException>(() => WorkspaceRules.Validate(workspace));
    }
}
