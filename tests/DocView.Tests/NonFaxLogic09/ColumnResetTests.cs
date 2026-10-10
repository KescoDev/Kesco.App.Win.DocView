using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ColumnResetTests
{
    [Fact]
    public async Task Reset_clears_multiple_styles_and_preserves_independent_layout_and_other_styles()
    {
        var work = Custom(DocumentListStyle.Work); var found = Custom(DocumentListStyle.Found); var other = Custom(DocumentListStyle.DiskImages);
        var original = new WorkspaceDisplayPreferences(new(MessagesVisible: false, LeftFraction: .4), [work, found, other]);
        var store = new Store(original);
        var display = new WorkspaceDisplayViewModel(store, NullLogger.Instance);
        try
        {
            await display.InitializeAsync();
            Assert.True(display.ResetDocumentProfiles([DocumentListStyle.Work, DocumentListStyle.Found]));
            Assert.Equal(original.Layout, display.Current.Layout);
            Assert.Same(other, Assert.Single(display.Current.Profiles));
            Assert.Equal(DocumentSort.Default, display.Profile(DocumentListStyle.Work).Sort);
            Assert.Equal(210, display.Profile(DocumentListStyle.Found).Columns.Single(column => column.Field == DocumentSortField.Title).Width);
        }
        finally { await display.DisposeAsync(); }
        Assert.Equal(1, store.Writes);
        Assert.Equal(original.Layout, store.Last!.Layout); Assert.Same(other, Assert.Single(store.Last.Profiles));
    }

    [Fact]
    public async Task Unreadable_profile_and_closed_owner_cannot_accept_global_reset()
    {
        var store = new Store(WorkspaceDisplayPreferences.Default) { Unreadable = true };
        var display = new WorkspaceDisplayViewModel(store, NullLogger.Instance);
        await display.InitializeAsync();
        Assert.False(display.ResetDocumentProfiles([DocumentListStyle.Work]));
        await display.DisposeAsync();
        Assert.False(display.ResetDocumentProfiles([DocumentListStyle.Work])); Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Invalid_scope_is_refused_before_any_reset_or_write()
    {
        var store = new Store(new(new(), [Custom(DocumentListStyle.Work)]));
        await using var display = new WorkspaceDisplayViewModel(store, NullLogger.Instance); await display.InitializeAsync();
        Assert.Throws<ArgumentException>(() => display.ResetDocumentProfiles([(DocumentListStyle)999]));
        Assert.Single(display.Current.Profiles); Assert.Equal(0, store.Writes);
    }

    private static DocumentListProfile Custom(DocumentListStyle style)
    {
        var profile = WorkspaceDisplayPreferences.DefaultProfile(style);
        return profile with { Sort = new([new(DocumentSortField.Number, false)]), Columns = profile.Columns.Select(column => column with { Width = 300 }).ToArray() };
    }
    private sealed class Store(WorkspaceDisplayPreferences original) : IWorkspaceDisplayStore
    {
        internal bool Unreadable;
        internal int Writes;
        internal WorkspaceDisplayPreferences? Last;
        public Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token) => Unreadable
            ? throw new InvalidDataException("Unknown profile version") : Task.FromResult(original);
        public Task WriteAsync(WorkspaceDisplayPreferences value, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Last = value; Writes++; return Task.CompletedTask; }
    }
}
