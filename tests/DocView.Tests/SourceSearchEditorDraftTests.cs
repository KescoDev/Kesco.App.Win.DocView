using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Source condition editor contracts: literal retention, explicit edits and atomic rejection of invalid choices.</summary>
public sealed class SourceSearchEditorDraftTests
{
    private static SearchEditorOption Option(string name, params (string Key, string Value)[] fields)
    {
        var editor = new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter());
        return editor.Apply("<Options/>", null, name, fields.ToDictionary(x => x.Key, x => x.Value)).Options.Single(x => x.Name == name);
    }

    [Fact]
    public void DocumentIdsRetainInvalidImportedTokensUntilExplicitRemovalAndSupportInt32Maximum()
    {
        var draft = new SearchIdListDraft("001,bad,,2147483647");
        Assert.Equal("001,bad,,2147483647", draft.Value());
        draft.Remove(1); draft.Pending = "2.147.483.647";
        Assert.Equal("2147483647,001,", draft.Value());
        draft.Pending = "2147483648";
        Assert.Throws<ArgumentException>(() => draft.Add());
        Assert.Equal(new[] { "001", "", "2147483647" }, draft.Items);
    }

    [Theory]
    [InlineData("Название", "contains")]
    [InlineData("Message.Incoming.Text", "prefix")]
    public void LiteralEditorRetainsRawTextAndOnlyPatchesExplicitlyChangedPosition(string name, string expected)
    {
        const string raw = "  Ö-АВ [%]_~ O'Brien  ";
        var state = new SearchTextEditorState(Option(name, ("value", raw), ("mode", "start"), ("future", "keep")));
        Assert.Equal(expected == "contains" ? DocumentTextPosition.Contains : DocumentTextPosition.Prefix, state.Position);
        Assert.Equal(raw, state.Attributes()["value"]); Assert.Single(state.Attributes());
        state.Position = expected == "contains" ? DocumentTextPosition.Prefix : DocumentTextPosition.Contains;
        Assert.Equal(name == "Название" ? "prefix" : "intext", state.Attributes()[name == "Название" ? "position" : "mode"]);
    }

    [Fact]
    public void UnknownTitlePositionRequiresCorrectionWhileFreeInputDoesNotGainAMode()
    {
        var title = new SearchTextEditorState(Option("Название", ("position", "future")));
        Assert.Null(title.Position); Assert.Throws<ArgumentException>(() => title.Attributes());
        title.Position = DocumentTextPosition.Contains; Assert.Equal("contains", title.Attributes()["position"]);
        var free = new SearchTextEditorState(Option("СтрокаПоиска", ("value", " 2026-10-01 ")));
        free.Position = null; Assert.Equal(" 2026-10-01 ", free.Attributes()["value"]); Assert.Single(free.Attributes());
    }

    [Fact]
    public void MissingNumberToggleKeepsDisabledLiteralAndDoesNotRewriteOldModeOnNoOp()
    {
        var state = new SearchNumberEditorState(Option("Номер", ("value", " АВ-1[%] "), ("mode", "no")));
        Assert.True(state.Missing); Assert.Single(state.Attributes());
        state.Missing = false; Assert.Equal("edges", state.Attributes()["position"]);
        Assert.Equal(" АВ-1[%] ", state.Attributes()["value"]);
        state.Missing = true; Assert.Single(state.Attributes());
        var explicitMissing = new SearchNumberEditorState(Option("Номер", ("position", "missing"), ("value", "kept")));
        explicitMissing.Missing = false; Assert.Equal("contains", explicitMissing.Attributes()["position"]);
    }

    [Theory]
    [InlineData("", "Today", SearchIntervalMode.AtMost)]
    [InlineData("Today", "", SearchIntervalMode.AtLeast)]
    [InlineData("Today", "Today", SearchIntervalMode.Equal)]
    public void DateTodayRemainsSymbolicWhenCalendarDisplayUsesCapturedDay(string min, string max, SearchIntervalMode mode)
    {
        var state = new SearchIntervalEditorState(Option("Дата", ("min", min), ("max", max)), new(2026, 10, 2));
        Assert.Equal(mode, state.Mode); Assert.Equal("02.10.2026", state.Equal);
        Assert.Equal(min, state.Attributes()["min"]); Assert.Equal(max, state.Attributes()["max"]);
    }

    [Fact]
    public void MalformedDateIsNotGuessedAndMissingDateIsLimitedToSourceCapability()
    {
        var invalid = new SearchIntervalEditorState(Option("Дата", ("min", "31.02.2026"), ("max", "31.02.2026")), new(2026, 10, 2));
        Assert.Equal("31.02.2026", invalid.Equal); Assert.Throws<ArgumentException>(() => invalid.Attributes());
        invalid.Mode = SearchIntervalMode.Missing; Assert.All(invalid.Attributes().Values, x => Assert.Equal("", x));
        var archived = new SearchIntervalEditorState(Option("Image.ДатаАрхивирования"), new(2026, 10, 2));
        archived.Mode = SearchIntervalMode.Missing; Assert.Throws<ArgumentException>(() => archived.Attributes());
    }

    [Fact]
    public void NumericUpperBoundDoesNotInventLowerBoundAndNormalizesOnlyNumericComma()
    {
        var state = new SearchIntervalEditorState(Option("СуммаДокумента", ("max", " 12,50 ")), new(2026, 10, 2));
        Assert.Equal(SearchIntervalMode.AtMost, state.Mode);
        Assert.Equal("", state.Attributes()["min"]); Assert.Equal("12.50", state.Attributes()["max"]);
    }

    [Fact]
    public void DescriptionInputDoesNotReplaceSelectedTermUntilAddAndInvalidBatchCannotPartlyChangeList()
    {
        var draft = new SearchDescriptionListDraft(Option("Описание", ("value", " A ,B,B"), ("mode", "AND")));
        draft.Select(1); draft.Pending = "new"; Assert.Equal(" A ,B,B", draft.Attributes()["value"]);
        draft.Pending = "new,,last"; Assert.Throws<ArgumentException>(() => draft.AddOrReplace());
        Assert.Equal(new[] { " A ", "B", "B" }, draft.Items);
        draft.Pending = " [%]_~ "; draft.AddOrReplace(); Assert.Equal(" A ,B, [%]_~ ", draft.Attributes()["value"]);
        Assert.False(draft.Attributes().ContainsKey("mode"));
    }

    [Fact]
    public void EmptyDescriptionUsesPendingLiteralOnOkButExistingListRequiresAdd()
    {
        var draft = new SearchDescriptionListDraft(Option("Описание")) { Pending = "  O'Brien[%]  " };
        Assert.Equal(draft.Pending, draft.Attributes()["value"]);
        draft.AddOrReplace(); draft.Pending = "ignored until Add"; Assert.Equal("  O'Brien[%]  ", draft.Attributes()["value"]);
    }

    [Fact]
    public void PrintedFormRemovalUsesPositionsAndInvalidNewNamesLeaveOriginalListUntouched()
    {
        var draft = new SearchPrintedFormListDraft(Option("ПечатнаяФорма", ("value", " A ;A;AA;A")));
        Assert.Throws<ArgumentException>(() => draft.Add(["valid", "bad;name"]));
        Assert.Equal(" A ;A;AA;A", draft.Attributes()["value"]);
        Assert.Throws<ArgumentOutOfRangeException>(() => draft.Remove([1, 9]));
        Assert.Equal(4, draft.Items.Count);
        draft.Remove([1, 1, 3]); Assert.Equal(" A ;AA", draft.Attributes()["value"]);
    }

    [Theory]
    [InlineData("Image.Хранилище")]
    [InlineData("Image.НеВХранилище")]
    public void StorageKeepsUnknownIdentityAndChoosesDescendantsFromDirectoryFacts(string name)
    {
        var draft = new SearchStorageDraft(Option(name, ("value", "000999"), ("subnodes", "TRUE")));
        Assert.Equal(999, draft.Id); Assert.Equal("000999", draft.Attributes()["value"]); Assert.Single(draft.Attributes());
        draft.Choose(new(7, null, "Parent", true)); Assert.True(draft.Subnodes); Assert.Single(draft.Attributes());
        draft.Choose(new(8, 7, "Leaf", false)); Assert.Equal("8", draft.Attributes()["value"]); Assert.Equal("false", draft.Attributes()["subnodes"]);
        Assert.Throws<ArgumentException>(() => draft.Choose(new(0, null, "Invalid", false))); Assert.Equal(8, draft.Id);
    }

    [Fact]
    public void ImageFormatCannotBecomeEmptyAndTransportTogglePreservesUnknownBits()
    {
        var format = new SearchChoiceDraft(Option("Image.ТипФайлаИзображения", ("value", "1")));
        format.Set(1, false); Assert.True(format.Selected(2)); Assert.Equal("2", format.Value);
        format.Set(2, false); Assert.True(format.Selected(1)); Assert.Equal("1", format.Value);
        var transport = new SearchChoiceDraft(Option("Image.SpreadOutHow", ("value", "016")));
        Assert.Equal("016", transport.Value); transport.Set(1, true); Assert.Equal("17", transport.Value);
        transport.Set(1, false); Assert.Equal("16", transport.Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => transport.Set(32, true)); Assert.Equal("16", transport.Value);
    }

    [Fact]
    public async Task EmployeeNamesResolveOnlyRealizedRowsWithoutChangingCsvOrDroppingMissingEmployees()
    {
        using var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>())
        { SearchEmployeeDirectory = [new(1, "Historical", 7, "", "", "", "", ""), new(2, "Other", 0, "", "", "", "", "")] };
        await using var draft = new SearchEmployeeListDraft(Option("Document.ChangedBy", ("value", "001,2,bad,,999,001"), ("mode", "AND")), CatalogWorkflowTests.Browser(store));
        await draft.ResolveNamesAsync([draft.First[0], draft.First[4]]);
        Assert.True(draft.First[0].NameResolved); Assert.False(draft.First[1].NameResolved); Assert.False(draft.First[4].NameResolved);
        Assert.Equal("001,2,bad,,999,001", draft.Attributes()["value"]); Assert.False(draft.Attributes().ContainsKey("mode"));
        draft.Remove(draft.First[0]); Assert.Equal("2,bad,,999,001", draft.Attributes()["value"]);
        Assert.Throws<ArgumentException>(() => draft.Add([new(3, "Good"), new(0, "Bad")])); Assert.Equal(5, draft.First.Count);
    }

    [Fact]
    public async Task SenderAndRecipientListsHaveIndependentEditsAndPreserveImportedMode()
    {
        using var store = CatalogWorkflowTests.Store();
        await using var draft = new SearchEmployeeListDraft(Option("Message.FromTo.Employees", ("value", "001,1"), ("value2", "002"), ("mode", "future")), CatalogWorkflowTests.Browser(store));
        draft.Add([new(3, "Recipient")], second: true); draft.Remove(draft.First[1]);
        Assert.Equal("001", draft.Attributes()["value"]); Assert.Equal("002,3", draft.Attributes()["value2"]);
        Assert.False(draft.Attributes().ContainsKey("mode"));
    }
}
