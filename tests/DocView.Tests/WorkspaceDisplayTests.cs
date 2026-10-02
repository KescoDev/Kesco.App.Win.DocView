using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>B02 local profile validation, atomic storage and owned asynchronous lifetime contracts.</summary>
public sealed class WorkspaceDisplayTests
{
    [Fact]
    public void HeaderCycleCopiesStatePromotesSecondaryAndEvictsSixthKey()
    {
        var source = new[] { new DocumentSortTerm(DocumentSortField.Title, true) };
        var sort = new DocumentSort(source); source[0] = new(DocumentSortField.Number, false);
        Assert.Equal(DocumentSortField.Title, sort.Terms[0].Field);
        var first = DocumentSort.Default.Click(DocumentSortField.Title); Assert.False(first.Terms[0].Ascending);
        var second = first.Click(DocumentSortField.Title); Assert.True(second.Terms[0].Ascending);
        var promoted = second.Click(DocumentSortField.Number).Click(DocumentSortField.Title);
        Assert.True(promoted.Terms[0].Ascending); Assert.Equal(DocumentSortField.Number, promoted.Terms[1].Field);
        var six = DocumentSort.Default;
        foreach (var field in Enum.GetValues<DocumentSortField>().Take(6)) six = six.Click(field);
        Assert.Equal(5, six.Terms.Count); Assert.DoesNotContain(six.Terms, x => x.Field == DocumentSortField.DocumentId);
        Assert.Equal(six, new DocumentSort(six.Terms)); Assert.Equal(six.GetHashCode(), new DocumentSort(six.Terms).GetHashCode());
    }

    [Fact]
    public void UntrustedOrderingAndColumnProfilesAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new DocumentSort([new(DocumentSortField.Title, true), new(DocumentSortField.Title, false)]));
        Assert.Throws<ArgumentException>(() => new DocumentSort([new((DocumentSortField)999, true)]));
        Assert.Throws<ArgumentException>(() => new DocumentSort(Enum.GetValues<DocumentSortField>().Take(6).Select(x => new DocumentSortTerm(x, true))));
        var profile = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work);
        var editor = new DocumentColumnsViewModel(profile);
        foreach (var row in editor.Columns) row.Visible = false;
        Assert.Throws<InvalidDataException>(() => editor.Accept());
        editor.Reset(); editor.Columns[0].Width = double.NaN;
        Assert.Throws<InvalidDataException>(() => editor.Accept());
        var duplicates = profile with { Columns = profile.Columns.Select(x => x with { Position = 0 }).ToArray() };
        Assert.Throws<InvalidDataException>(() => new WorkspaceDisplayPreferences(new(), [duplicates]).Validate());
        Assert.Throws<InvalidDataException>(() => new WorkspaceDisplayPreferences(new(LeftFraction: .9), []).Validate());
    }

    [Fact]
    public void DetachedEditorCancelPreservesLiveStateAndApplyDropsHiddenSortKeys()
    {
        var original = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Found) with
        { Sort = DocumentSort.Default.Click(DocumentSortField.Title).Click(DocumentSortField.Number) };
        var editor = new DocumentColumnsViewModel(original);
        var title = editor.Columns.Single(x => x.Field == DocumentSortField.Title); title.Visible = false; title.Width = 321;
        editor.Move(title, 1);
        Assert.True(original.Columns.Single(x => x.Field == DocumentSortField.Title).Visible);
        Assert.Equal(210, original.Columns.Single(x => x.Field == DocumentSortField.Title).Width);
        var applied = editor.Accept(); Assert.Single(applied.Sort.Terms); Assert.Equal(DocumentSortField.Number, applied.Sort.Terms[0].Field);
        Assert.Equal(2, applied.Columns.Single(x => x.Field == DocumentSortField.Title).Position);
        editor.Reset(); Assert.Equal(DocumentSort.Default, editor.Accept().Sort);
    }

    [Fact]
    public async Task JsonRoundTripIsIsolatedAndCancelledReplacementPreservesPreviousFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), "docview-display-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "one.json"); var store = new JsonWorkspaceDisplayStore(path);
            Assert.Equal(WorkspaceDisplayPreferences.Default, await store.ReadAsync(default));
            var profile = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Catalog) with { Sort = DocumentSort.Default.Click(DocumentSortField.Number) };
            var saved = new WorkspaceDisplayPreferences(new(2, false, .31, 210, 70, 180, 140), [profile]);
            await store.WriteAsync(saved, default); var read = await store.ReadAsync(default);
            Assert.Equal(saved.Layout, read.Layout); Assert.Equal(profile.Sort, Assert.Single(read.Profiles).Sort);
            Assert.Equal(profile.Columns, read.Profiles[0].Columns);
            Assert.Empty((await new JsonWorkspaceDisplayStore(Path.Combine(directory, "two.json")).ReadAsync(default)).Profiles);
            byte[] original = await File.ReadAllBytesAsync(path);
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.WriteAsync(saved with { Layout = new() }, cancel.Token));
            Assert.Equal(original, await File.ReadAllBytesAsync(path)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("{\"Version\":99,\"Layout\":{},\"Profiles\":[]}")]
    [InlineData("{\"Version\":1,\"Layout\":null,\"Profiles\":[]}")]
    public async Task InvalidJsonCannotReachLayout(string text)
    {
        string path = Path.Combine(Path.GetTempPath(), "docview-profile-" + Guid.NewGuid().ToString("N") + ".json");
        try { await File.WriteAllTextAsync(path, text); await Assert.ThrowsAsync<InvalidDataException>(() => new JsonWorkspaceDisplayStore(path).ReadAsync(default)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task OversizeProfileIsRejectedBeforeDeserialization()
    {
        string path = Path.Combine(Path.GetTempPath(), "docview-profile-" + Guid.NewGuid().ToString("N") + ".json");
        try { await File.WriteAllBytesAsync(path, new byte[65537]); await Assert.ThrowsAsync<InvalidDataException>(() => new JsonWorkspaceDisplayStore(path).ReadAsync(default)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ClosingCancelsAndObservesSingleSharedInitialization()
    {
        var store = new LoadingStore(); var controller = new WorkspaceDisplayViewModel(store, NullLogger.Instance);
        var load = controller.InitializeAsync(); Assert.Same(load, controller.InitializeAsync()); await store.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var first = controller.DisposeAsync().AsTask(); var second = controller.DisposeAsync().AsTask(); Assert.Same(first, second);
        await first.WaitAsync(TimeSpan.FromSeconds(2)); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        Assert.True(store.Cancelled); Assert.Equal(1, store.Reads);
    }

    [Fact]
    public async Task BusySaveCoalescesLatestProfileAndShutdownDrainsIt()
    {
        var store = new SavingStore(); await using var controller = new WorkspaceDisplayViewModel(store, NullLogger.Instance); await controller.InitializeAsync();
        controller.SetLayout(new(TreeHeight: 200)); await store.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        for (int i = 201; i <= 300; i++) controller.SetLayout(new(TreeHeight: i));
        store.Release.TrySetResult(); await controller.DisposeAsync();
        Assert.Equal(2, store.Saved.Count); Assert.Equal(300, store.Saved[^1].Layout.TreeHeight);
        Assert.Equal(1, store.MaximumConcurrent);
    }

    [Fact]
    public async Task LocalReadDeadlineRetainsDefaultsInsteadOfPreventingArchiveStartup()
    {
        await using var controller = new WorkspaceDisplayViewModel(new DeadlineStore(), NullLogger.Instance);
        await controller.InitializeAsync(); Assert.Equal(WorkspaceDisplayPreferences.Default, controller.Current);
        controller.SetLayout(new(TreeHeight: 220)); Assert.Equal(220, controller.Current.Layout.TreeHeight);
    }

    private sealed class DeadlineStore : IWorkspaceDisplayStore
    {
        public Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token) => Task.FromException<WorkspaceDisplayPreferences>(new OperationCanceledException(new CancellationToken(true)));
        public Task WriteAsync(WorkspaceDisplayPreferences value, CancellationToken token) => Task.CompletedTask;
    }

    private sealed class LoadingStore : IWorkspaceDisplayStore
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Reads; internal bool Cancelled;
        public async Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token)
        { Reads++; Started.TrySetResult(); try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } catch (OperationCanceledException) { Cancelled = true; throw; } return WorkspaceDisplayPreferences.Default; }
        public Task WriteAsync(WorkspaceDisplayPreferences value, CancellationToken token) => throw new InvalidOperationException("No save during cancelled initialization.");
    }
    private sealed class SavingStore : IWorkspaceDisplayStore
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly List<WorkspaceDisplayPreferences> Saved = [];
        internal int MaximumConcurrent; private int concurrent;
        public Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token) => Task.FromResult(WorkspaceDisplayPreferences.Default);
        public async Task WriteAsync(WorkspaceDisplayPreferences value, CancellationToken token)
        { int active = Interlocked.Increment(ref concurrent); MaximumConcurrent = Math.Max(MaximumConcurrent, active); try { if (Saved.Count == 0) { Started.TrySetResult(); await Release.Task.WaitAsync(token); } Saved.Add(value); } finally { Interlocked.Decrement(ref concurrent); } }
    }
}
