using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class UnifiedProfile57Tests
{
    [Fact]
    public async Task WorkMigrationIsOneAuthorityAcrossMainListsAndPreservesHistoricProfiles()
    {
        var work = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work) with { Sort = DocumentSort.Default.Click(DocumentSortField.Title) };
        var catalog = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Catalog) with { Sort = DocumentSort.Default.Click(DocumentSortField.Number) };
        var store = new Store(new(new(),[work,catalog]));
        await using var vm = new WorkspaceDisplayViewModel(store,NullLogger.Instance); await vm.InitializeAsync();
        foreach(var style in new[]{DocumentListStyle.Work,DocumentListStyle.SharedWork,DocumentListStyle.Found,DocumentListStyle.SavedQuery,DocumentListStyle.Catalog,DocumentListStyle.Document,DocumentListStyle.DiskImages})
            Assert.Same(vm.Profile(DocumentListStyle.Work),vm.Profile(style));
        Assert.Equal(work.Sort,vm.Profile(DocumentListStyle.Catalog).Sort);
        var columns = work.Columns.Select(column => column.Field == DocumentSortField.Title ? column with { Width = 321 } : column).ToArray();
        vm.SetProfile(vm.Profile(DocumentListStyle.Catalog) with { Columns = columns });
        Assert.Equal(321,vm.Profile(DocumentListStyle.DiskImages).Columns.Single(column => column.Field == DocumentSortField.Title).Width);
        Assert.Equal(new[]{work,catalog},vm.Current.Profiles);
        await vm.DisposeAsync(); Assert.NotNull(store.Last?.UnifiedProfile); Assert.Equal(new[]{work,catalog},store.Last!.Profiles);
    }
    [Fact]
    public async Task ExistingUnifiedProfileWinsOverOldWorkAndCorruptStoreCannotBeOverwritten()
    {
        var unified = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work) with { Sort = DocumentSort.Default.Click(DocumentSortField.Description) };
        var store = new Store(new(new(),[WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work)]) { UnifiedProfile=unified });
        await using var good = new WorkspaceDisplayViewModel(store,NullLogger.Instance); await good.InitializeAsync(); Assert.Same(unified,good.Profile(DocumentListStyle.Found));
        var badStore = new Store(WorkspaceDisplayPreferences.Default) { FailRead = true };
        await using var bad = new WorkspaceDisplayViewModel(badStore,NullLogger.Instance); await bad.InitializeAsync(); Assert.False(bad.CanPersist);
        bad.SetProfile(unified); await bad.DisposeAsync(); Assert.Null(badStore.Last);
    }
    [Fact]
    public async Task UnifiedProfileRoundTripsAndCancelledWritePreservesOldSettings()
    {
        string root=Path.Combine(Path.GetTempPath(),"docview-a57-profile-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string path=Path.Combine(root,"display.json"); var store = new JsonWorkspaceDisplayStore(path);
            var unified=WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work) with { Sort=DocumentSort.Default.Click(DocumentSortField.TypeName) };
            var expected=new WorkspaceDisplayPreferences(new(),[]) { UnifiedProfile=unified };
            await store.WriteAsync(expected,default); var result=await store.ReadAsync(default);
            Assert.Equal(unified.Sort,result.UnifiedProfile!.Sort); Assert.Equal(unified.Columns,result.UnifiedProfile.Columns);
            byte[] original=await File.ReadAllBytesAsync(path); using var cancellation=new CancellationTokenSource(); cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>store.WriteAsync(expected with { UnifiedProfile=null },cancellation.Token));
            Assert.Equal(original,await File.ReadAllBytesAsync(path));
        }
        finally { Directory.Delete(root,true); }
    }
    private sealed class Store(WorkspaceDisplayPreferences initial) : IWorkspaceDisplayStore
    {
        internal WorkspaceDisplayPreferences? Last; internal bool FailRead;
        public Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token) => FailRead ? Task.FromException<WorkspaceDisplayPreferences>(new InvalidDataException()) : Task.FromResult(initial);
        public Task WriteAsync(WorkspaceDisplayPreferences preferences,CancellationToken token) { Last=preferences; return Task.CompletedTask; }
    }
}
