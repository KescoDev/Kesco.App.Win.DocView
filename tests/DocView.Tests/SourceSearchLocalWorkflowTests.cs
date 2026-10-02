using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Behavioral contracts for the wired B08 source entry, read-only nested selection and stale-access recovery.</summary>
public sealed class SourceSearchLocalWorkflowTests
{
    private static SearchCriteriaXmlEditor Editor() => new(new LegacySearchXmlAdapter());
    private static FoundCriteriaSearch Query(int id) => new([new DocumentIdsCriterion([id])], FoundSearchMode.Replace);
    private static DocumentDetails Card(int id) => new(id, $"Документ {id}", "Договор", id.ToString(), new(2026, 10, 1), "", 0, null, new(2026, 10, 1), new(2026, 10, 1));
    private static SearchResultsBrowser Browser(ISearchResultsReader reader) => new(reader, NullLogger<SearchResultsBrowser>.Instance);
    private static SimulatedSearchResultsReader Reader(SimulatedFoundSearchStore found) => new(found,
        new Dictionary<int, ISavedQueryStore>(), [Card(1), Card(2)]);

    [Fact]
    public async Task FindIdEntryOpensOnlyItsCodeEditorAndConsumptionPreservesRawCodeInput()
    {
        var editor = Editor(); string xml = await new SearchEntryDrafts(editor).ByIdAsync();
        var option = Assert.Single(editor.Read(xml).Options); Assert.Equal("КодДокумента", option.Name); Assert.Equal("true", option.Attributes["open"]);
        var consumed = editor.Apply(xml, option.Index, option.Name, new Dictionary<string, string> { ["open"] = "false" });
        Assert.Equal("false", Assert.Single(consumed.Options).Attributes["open"]);
        Assert.Empty(editor.Read(SearchEntryDrafts.Empty).Options);
    }
    [Theory]
    [InlineData("  MÖ-1 [%] _~ <A&B>  ")]
    [InlineData("№АВ-123; 2026-10-01")]
    public async Task DocBlockEntryPreservesLiteralInputAcrossXmlSerialization(string text)
    {
        var editor = Editor(); var xml = await new SearchEntryDrafts(editor).FromTextAsync(text);
        var option = Assert.Single(editor.Read(xml).Options); Assert.Equal("СтрокаПоиска", option.Name); Assert.Equal(text, option.Attributes["value"]);
    }
    [Fact]
    public async Task EmptyDocBlockInputRequiresExplicitUnrestrictedReview()
    {
        var drafts = new SearchEntryDrafts(Editor()); Assert.Equal(SearchEntryDrafts.Empty, await drafts.FromTextAsync(""));
        var found = new SimulatedFoundSearchStore([new(1, "Один", "", "", null)]);
        await using var controller = new FoundSearchController(new(found, NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(new LegacySearchXmlAdapter()));
        await controller.ReviewXmlForSelectionAsync(SearchEntryDrafts.Empty);
        Assert.True(controller.CanConfirmXml); Assert.Null(controller.ReviewedReadQuery);
        await controller.ConfirmXmlSearchAsync(); Assert.NotNull(controller.ReviewedReadQuery);
        Assert.Empty((await found.ReadAsync(new(), default)).Items);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NestedReviewAndExplicitOmissionNeverReplacePersistedFound(bool brokenCondition)
    {
        var found = new SimulatedFoundSearchStore([new(1, "Один", "", "", null), new(2, "Два", "", "", null)]);
        var service = new FoundSearchService(found, NullLogger<FoundSearchService>.Instance);
        await service.SearchAsync(new FoundIdSearch([1], FoundSearchMode.Replace), default);
        await using var controller = new FoundSearchController(service, new SearchXmlAnalyzer(new LegacySearchXmlAdapter()));
        string xml = "<Options><Option name='КодДокумента' value='2'/>" + (brokenCondition ? "<Option name='future' value='keep'/>" : "") + "</Options>";
        await controller.ReviewXmlForSelectionAsync(xml);
        if (brokenCondition) { Assert.True(controller.CanConfirmXml); Assert.Null(controller.ReviewedReadQuery); await controller.ConfirmXmlSearchAsync(); }
        var query = Assert.IsType<FoundCriteriaSearch>(controller.ReviewedReadQuery);
        var rows = await Browser(Reader(found)).DocumentsAsync(new AdHocQueryDocumentContext(1, query), new(), default);
        Assert.Equal(2, Assert.Single(rows.Items).DocumentId);
        Assert.Equal(1, Assert.Single((await found.ReadAsync(new(), default)).Items).DocumentId);
    }
    [Fact]
    public async Task EditingInvalidatesReadOnlyConfirmationAndMalformedEnvelopeNeverBecomesUnrestricted()
    {
        var found = new SimulatedFoundSearchStore([]);
        await using var controller = new FoundSearchController(new(found, NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(new LegacySearchXmlAdapter()));
        await controller.ReviewXmlForSelectionAsync(SearchEntryDrafts.Empty); Assert.True(controller.CanConfirmXml);
        controller.InvalidateXmlReview(); await controller.ConfirmXmlSearchAsync(); Assert.Null(controller.ReviewedReadQuery);
        await controller.ReviewXmlForSelectionAsync("<Options"); Assert.False(controller.CanConfirmXml); Assert.Null(controller.ReviewedReadQuery);
    }
    [Theory]
    [InlineData(1, 1, CatalogLinkDirection.Results, true)]
    [InlineData(1, 1, CatalogLinkDirection.Bases, false)]
    [InlineData(1, 2, CatalogLinkDirection.Results, false)]
    [InlineData(2, 1, CatalogLinkDirection.Results, false)]
    public async Task LinkedPreviewRequiresMatchingSourceActualOperatorAndCurrentDirectedRelation(int employee, int sourceQueryId, CatalogLinkDirection direction, bool allowed)
    {
        var found = new SimulatedFoundSearchStore([new(1, "Один", "", "", null), new(2, "Два", "", "", null)], links: [new(1, 2)]);
        var browser = Browser(Reader(found)); var origin = new AdHocQueryDocumentContext(employee, Query(sourceQueryId));
        var result = await browser.DetailsAsync(new SearchLinkedPreviewContext(origin, 1, 2, direction), 2, default);
        Assert.Equal(allowed, result is not null);
        if (allowed) Assert.Null(await browser.DetailsAsync(origin, 2, default));
        Assert.Empty((await found.ReadAsync(new(), default)).Items);
    }
    [Fact]
    public void LinkedDraftPreservesImportedIdentityOnNoOpAndRequiresAnchorAndDirection()
    {
        var option = Editor().Read("<Options><Option name='СвязанСДокументом' ID='0000000001' Osnovaniya='TRUE' future='keep'/></Options>").Options.Single();
        var draft = new SearchLinkedDocumentDraft(option); Assert.Empty(draft.Attributes());
        draft.Choose(Card(1)); Assert.Empty(draft.Attributes()); draft.Bases = draft.Results = false;
        Assert.Throws<ArgumentException>(() => draft.Attributes()); draft.Results = true; draft.Choose(Card(2));
        var patched = Editor().Apply("<Options><Option name='СвязанСДокументом' ID='0000000001' Osnovaniya='TRUE' future='keep'/></Options>", 0, option.Name, draft.Attributes());
        Assert.Equal("2", patched.Options[0].Attributes["ID"]); Assert.Equal("keep", patched.Options[0].Attributes["future"]);
        Assert.Throws<ArgumentException>(() => new SearchLinkedDocumentDraft(Editor().Read("<Options><Option name='СвязанСДокументом' ID='bad'/></Options>").Options.Single()).Attributes());
    }
    [Fact]
    public async Task PickerDoesNotChooseFirstRowAndRechecksRevokedAccessBeforeAccept()
    {
        var reader = new ControlledReader(); await using var picker = new SearchDocumentPickerController(Browser(reader), 1, Query(1));
        await picker.LoadPageAsync(); Assert.Null(picker.SelectedId); Assert.False(picker.CanAccept);
        await picker.SelectAsync(999); Assert.Null(picker.Details);
        await picker.SelectAsync(1); Assert.True(picker.CanAccept);
        reader.Allow = false; Assert.Null(await picker.AcceptAsync()); Assert.False(picker.CanAccept);
        Assert.Contains("не доступен", picker.Status);
    }
    [Fact]
    public async Task AcceptanceIgnoringCancellationCannotReturnAfterSelectionChanged()
    {
        var reader = new ControlledReader(); await using var picker = new SearchDocumentPickerController(Browser(reader), 1, Query(1));
        await picker.LoadPageAsync(); await picker.SelectAsync(1); reader.BlockOne = true;
        var acceptance = picker.AcceptAsync(); await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await picker.SelectAsync(2); reader.Release.TrySetResult(Card(1));
        Assert.Null(await acceptance); Assert.Equal(2, picker.Details?.DocumentId);
    }
    [Fact]
    public async Task CancellationAndPageChangesClearTheOldAcceptableCard()
    {
        var reader = new ControlledReader(); await using var picker = new SearchDocumentPickerController(Browser(reader), 1, Query(1));
        await picker.LoadPageAsync(); await picker.SelectAsync(1);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); Assert.Null(await picker.AcceptAsync(cancelled.Token));
        await picker.LoadPageAsync(100); Assert.Null(picker.Details); Assert.False(picker.CanAccept);
    }
    [Fact]
    public async Task SavedIdentityLocationRetainsOnlyItsNamePageAndDoesNotLoadXmlForAllNames()
    {
        using var queries = new SimulatedSavedQueryStore(Enumerable.Range(1, 230).Select(i => new SavedQuerySnapshot(i, $"Запрос {i:000}", "<Options/>")));
        var found = new SimulatedFoundSearchStore([]);
        var reader = new SimulatedSearchResultsReader(found, new Dictionary<int, ISavedQueryStore> { [1] = queries }, []);
        var browser = Browser(reader); Assert.Equal(200, await browser.LocateQueryAsync(1, 210));
        var page = await browser.QueriesAsync(1, new(200), default); Assert.Equal(30, page.Items.Count); Assert.Contains(page.Items, x => x.Id == 210);
        Assert.Null(await browser.LocateQueryAsync(1, 999)); Assert.Null(await browser.LocateQueryAsync(2, 210));
    }
    private sealed class ControlledReader : ISearchResultsReader
    {
        internal bool Allow = true, BlockOne;
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<DocumentDetails?> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, PageRequest page, CancellationToken token)
            => Task.FromResult(new FoundDocumentPage(page.Offset == 0 ? [new(1, "Один", "", "", null), new(2, "Два", "", "", null)] : [], false));
        public Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context, int id, CancellationToken token)
        { if (BlockOne && id == 1) { Entered.TrySetResult(); return Release.Task; } return Task.FromResult(Allow ? Card(id) : null); }
        public Task<SavedQueryPage> ReadQueriesAsync(int employeeId, PageRequest page, CancellationToken token) => Task.FromResult(new SavedQueryPage([], false));
        public Task<SavedQuerySnapshot?> ReadQueryAsync(int employeeId, int id, CancellationToken token) => Task.FromResult<SavedQuerySnapshot?>(null);
    }
}
