using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>List editor business rules and event queue tests independent of WPF, database and production employees.</summary>
public sealed class MailingListTests
{
    private static MailingListService Service(IMailingListStore store, TimeSpan? timeout = null) => new(store, NullLogger<MailingListService>.Instance, timeout);
    [Fact]
    public async Task NameAndMembersAreValidatedBeforeWriteWithNoNormalizationOrDuplicateIdentities()
    {
        var fake = new Probe(); var service = Service(fake);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null, "", [1], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null, new('x', 101), [1], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null, "valid", [], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ShareAsync(1, [0], default)); Assert.Equal(0, fake.Writes);
        Assert.Equal(4, await service.SaveAsync(null, " name ", [2, 2, 3], default)); Assert.Equal(" name ", fake.SavedName); Assert.Equal(new[] { 2, 3 }, fake.SavedMembers);
        await service.ShareAsync(4, [], default); Assert.Empty((await fake.Inner.GetAsync(4, default))!.SharedWith);
    }
    [Fact]
    public async Task NonOwnerSharedListsStayReadOnlyAndSubstitutionOnlyChangesVisibility()
    {
        bool grant = false; var store = new SimulatedMailingListStore(() => grant); var service = Service(store);
        Assert.Null(await service.GetAsync(2, default)); Assert.False((await service.GetAsync(3, default))!.List.CanEdit);
        grant = true; Assert.NotNull(await service.GetAsync(2, default));
        Assert.Null(await service.SaveAsync(2, "forged", [1], default)); Assert.False(await service.ShareAsync(2, [1], default)); Assert.False(await service.DeleteAsync(2, default));
        grant = false; Assert.Null(await service.GetAsync(2, default));
    }
    [Fact]
    public async Task EditorRequiresExplicitRemovalAndDeleteConfirmationAndPreservesSharing()
    {
        var store = new SimulatedMailingListStore(); await using var controller = new MailingListViewModel(Service(store));
        await controller.RefreshAsync(); await controller.BeginAsync(1, MailingListEditMode.Sharing);
        await controller.SearchAsync(""); controller.AddEmployee(controller.SearchResults.Single(x => x.Id == 2)); controller.AddEmployee(controller.SearchResults.Single(x => x.Id == 2));
        Assert.Single(controller.Employees); await controller.SaveAsync(); Assert.True(controller.LastWriteSucceeded); await controller.CloseEditorAsync();
        await controller.BeginAsync(1, MailingListEditMode.Members); controller.Name = "changed";
        controller.RemoveEmployees([2], false); Assert.Equal(2, controller.Employees.Count); controller.RemoveEmployees([2], true); Assert.Equal(3, Assert.Single(controller.Employees).Id);
        await controller.SaveAsync(); await controller.CloseEditorAsync(); var details = (await store.GetAsync(1, default))!;
        Assert.Equal(2, Assert.Single(details.SharedWith).Id); Assert.Equal(3, Assert.Single(details.Members).Id);
        await controller.BeginAsync(1, MailingListEditMode.Delete); await controller.SaveAsync(); Assert.NotNull(await store.GetAsync(1, default));
        await controller.SaveAsync(true); Assert.Null(await store.GetAsync(1, default));
    }
    [Fact]
    public async Task DuplicateSaveSharesAcceptedTaskAndLateConfirmationSurvivesEditorClose()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new Probe { SaveOverride = (_, _, _, _) => { entered.TrySetResult(); return release.Task; } };
        await using var controller = new MailingListViewModel(Service(fake)); controller.BeginCreate([new(2, "test")]); controller.Name = "captured";
        var first = controller.SaveAsync(); await entered.Task.WaitAsync(TimeSpan.FromSeconds(3)); Assert.Same(first, controller.SaveAsync());
        var close = controller.CloseEditorAsync(); Assert.False(close.IsCompleted); release.SetResult(42); await close;
        Assert.True(controller.LastWriteSucceeded); Assert.Equal(1, fake.Writes); Assert.Equal(MailingListEditMode.None, controller.Mode);
    }
    [Fact]
    public async Task UnknownSaveDoesNotRetryAndRequiresExplicitRefreshAfterClosingDraft()
    {
        var fake = new Probe { SaveOverride = (_, _, _, _) => throw new MailingListException("test") };
        await using var controller = new MailingListViewModel(Service(fake)); controller.BeginCreate([new(2, "test")]); controller.Name = "retained";
        await controller.SaveAsync(); Assert.True(controller.RequiresRefresh); Assert.Equal("retained", controller.Name);
        await controller.SaveAsync(); Assert.Equal(1, fake.Writes); await controller.CloseEditorAsync(); controller.BeginCreate(); Assert.Equal(MailingListEditMode.None, controller.Mode);
        await controller.RefreshAsync(); Assert.False(controller.RequiresRefresh); controller.BeginCreate(); Assert.Equal(MailingListEditMode.Create, controller.Mode);
    }
    [Fact]
    public async Task DeadlineAndShutdownCancelProviderAndNeverRepeatWrite()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new Probe { SaveOverride = async (_, _, _, token) => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); return 1; } };
        await Assert.ThrowsAsync<TimeoutException>(() => Service(fake, TimeSpan.FromMilliseconds(20)).SaveAsync(null, "timeout", [2], default));
        var controller = new MailingListViewModel(Service(fake)); controller.BeginCreate([new(2, "test")]); controller.Name = "cancelled";
        var save = controller.SaveAsync(); await controller.DisposeAsync(); await save; Assert.True(controller.RequiresRefresh); Assert.Equal(2, fake.Writes);
    }
    [Fact]
    public void EmployeeQueryPreservesLegacyVisualLetterNormalizationAndRejectsOversize()
    {
        Assert.Equal("abekmhopctxe", EmployeeSearch.Fold("АВЕКМНОРСТХЁ"));
        var query = new EmployeeSearch("  Иванов.И*ван  "); Assert.Equal(new[] { "Иванов", "Иван" }, query.Words); Assert.False(query.Browse);
        Assert.True(new EmployeeSearch("  ").Browse); Assert.Empty(new EmployeeSearch("***").Words);
        Assert.Throws<ArgumentException>(() => new EmployeeSearch(new('x', 201)));
    }
    private sealed class Probe : IMailingListStore
    {
        internal SimulatedMailingListStore Inner { get; } = new(); internal int Writes; internal string? SavedName; internal IReadOnlyList<int>? SavedMembers;
        internal Func<int?, string, IReadOnlyList<int>, CancellationToken, Task<int?>>? SaveOverride;
        public Task<SelectionPage<MailingListSummary>> ListAsync(PageRequest page, bool order, CancellationToken token) => Inner.ListAsync(page, order, token);
        public Task<MailingListDetails?> GetAsync(int id, CancellationToken token) => Inner.GetAsync(id, token);
        public Task<SelectionPage<MessageEmployee>> SearchEmployeesAsync(string query, PageRequest page, CancellationToken token) => Inner.SearchEmployeesAsync(query, page, token);
        public Task<int?> SaveAsync(int? id, string name, IReadOnlyList<int> members, CancellationToken token)
        { Writes++; SavedName = name; SavedMembers = members; return SaveOverride is { } action ? action(id, name, members, token) : Inner.SaveAsync(id, name, members, token); }
        public Task<bool> ShareAsync(int id, IReadOnlyList<int> employees, CancellationToken token) => Inner.ShareAsync(id, employees, token);
        public Task<bool> DeleteAsync(int id, CancellationToken token) => Inner.DeleteAsync(id, token);
    }
}
