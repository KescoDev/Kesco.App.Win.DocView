using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class CatalogLookupTests
{
    private static SimulatedCatalogStore Store() => new([], [], Enum.GetValues<LookupKind>().ToDictionary(x => x,
        x => (IReadOnlyList<LookupEntry>)[new(1, "O'Brien_%[x]~"), new(2, "Обычное имя"), new(3, "Имя;разделитель")]), new(1));

    [Theory]
    [InlineData(LookupKind.CurrentOrganization)]
    [InlineData(LookupKind.DocumentType)]
    [InlineData(LookupKind.Person)]
    [InlineData(LookupKind.Employee)]
    [InlineData(LookupKind.Storage)]
    [InlineData(LookupKind.PrintedForm)]
    [InlineData(LookupKind.Stamp)]
    [InlineData(LookupKind.Territory)]
    [InlineData(LookupKind.OrganizationForm)]
    [InlineData(LookupKind.PersonTheme)]
    [InlineData(LookupKind.BusinessProject)]
    [InlineData(LookupKind.FinancialType)]
    [InlineData(LookupKind.Accounting)]
    public async Task Every_lookup_keeps_literal_metacharacters_and_does_not_auto_select(LookupKind kind)
    {
        using var store = Store(); await using var picker = new LookupViewModel(CatalogWorkflowTests.Browser(store), kind, "999");
        await picker.SearchAsync("_%[x]~"); Assert.Equal(1, Assert.Single(picker.Items).Id);
        Assert.Equal(999, Assert.Single(picker.Selected).Id); Assert.Equal("999", picker.BuildValue());
        await picker.SearchAsync("не существует"); Assert.Empty(picker.Items); Assert.Equal("999", picker.BuildValue());
    }

    [Fact]
    public async Task Type_flags_and_unknown_ids_survive_loading_until_explicit_apply()
    {
        using var store = Store(); await using var picker = new LookupViewModel(CatalogWorkflowTests.Browser(store), LookupKind.DocumentType, " +1SC,999C", LookupValueFormat.Types);
        await picker.SearchAsync(""); Assert.True(picker.Selected[0].Observed); Assert.False(picker.Selected[1].Observed);
        Assert.Equal(" +1SC,999C", picker.BuildValue());
        picker.Selected[0].Descendants = false; Assert.Equal("1S,999C", picker.BuildValue());
        await picker.SearchAsync("не существует"); Assert.False(picker.Selected[0].Observed);
        Assert.Equal("1S,999C", picker.BuildValue());
    }

    [Fact]
    public async Task Invalid_original_id_is_visible_and_cannot_disappear_through_an_unrelated_edit()
    {
        using var store = Store(); await using var picker = new LookupViewModel(CatalogWorkflowTests.Browser(store), LookupKind.Employee, "1,bad");
        Assert.Equal("1,bad", picker.BuildValue()); Assert.Null(picker.Selected[1].Id);
        await picker.SearchAsync(""); picker.Add(picker.Items.Single(x => x.Id == 2));
        Assert.Throws<ArgumentException>(() => picker.BuildValue());
        picker.Remove(picker.Selected.Single(x => x.Id is null)); Assert.Equal("1,2", picker.BuildValue());
    }

    [Theory]
    [InlineData(LookupValueFormat.Pairs)]
    [InlineData(LookupValueFormat.Names)]
    public async Task Separator_in_a_catalog_caption_is_not_silently_rewritten(LookupValueFormat format)
    {
        using var store = Store(); await using var picker = new LookupViewModel(CatalogWorkflowTests.Browser(store), LookupKind.PrintedForm, "", format);
        await picker.SearchAsync(""); picker.Add(picker.Items.Single(x => x.Id == 3));
        Assert.Throws<ArgumentException>(() => picker.BuildValue()); Assert.Equal("Имя;разделитель", Assert.Single(picker.Selected).Caption);
    }

    [Fact]
    public async Task Single_choice_replaces_only_after_explicit_selection_and_rejects_stale_rows()
    {
        using var store = Store(); await using var picker = new LookupViewModel(CatalogWorkflowTests.Browser(store), LookupKind.Storage, "999", multiple: false);
        await picker.SearchAsync(""); var stale = picker.Items.Single(x => x.Id == 1);
        await picker.SearchAsync("Обычное"); Assert.Throws<ArgumentException>(() => picker.Add(stale)); Assert.Equal("999", picker.BuildValue());
        picker.Add(Assert.Single(picker.Items)); Assert.Equal("2", picker.BuildValue());
    }

    [Fact]
    public async Task Application_deadline_cancels_provider_without_replacing_original_draft()
    {
        using var store = Store(); var provider = new WaitingLookup(); var browser = new CatalogBrowser(store, provider, store, store, NullLogger<CatalogBrowser>.Instance, TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAsync<TimeoutException>(() => browser.LookupAsync(LookupKind.Person, "", new(), default)); Assert.True(provider.Cancelled);
        await using var picker = new LookupViewModel(browser, LookupKind.Person, "999"); await picker.SearchAsync("");
        Assert.False(picker.IsBusy); Assert.Equal("999", picker.BuildValue()); Assert.Contains("недоступен", picker.Status);
    }

    private sealed class WaitingLookup : ILookupReader
    {
        public bool Cancelled { get; private set; }
        public async Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token)
        { try { await Task.Delay(Timeout.Infinite, token); return new([], false); } catch (OperationCanceledException) { Cancelled = true; throw; } }
    }
}
