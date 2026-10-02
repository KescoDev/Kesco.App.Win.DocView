using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Audited legacy XML semantics and DIV-008 explicit-review contract, without a UI or database.</summary>
public sealed class SearchXmlExecutionTests
{
    private static SearchXmlAnalyzer Analyzer() => new(new LegacySearchXmlAdapter());
    private static readonly DateTime Today = new(2026, 10, 1);
    private static SimulatedFoundSearchStore Store() => new([
        new(1, "a", "type", "1", Today), new(2, "b", "type", "2", Today.AddDays(1)), new(3, "c", "type", "3", null)]);
    private static FoundSearchViewModel Controller(IFoundSearchStore store, ISearchXmlAnalyzer? analyzer = null) =>
        new(new(store, NullLogger<FoundSearchService>.Instance), analyzer ?? Analyzer());

    [Theory]
    [InlineData("", null, null)]
    [InlineData("min='01.10.2026'", "2026-10-01", null)]
    [InlineData("max='01.10.2026'", null, "2026-10-02")]
    [InlineData("min='01.10.2026' max='01.10.2026'", "2026-10-01", "2026-10-02")]
    [InlineData("min='01.10.2026' max='03.10.2026'", "2026-10-01", "2026-10-04")]
    [InlineData("min='03.10.2026' max='01.10.2026'", "2026-10-03", "2026-10-02")]
    [InlineData("min='Today' max='Today'", "2026-10-01", "2026-10-02")]
    [InlineData("min='Today'", "2026-10-01", null)]
    [InlineData("max='Today'", null, "2026-10-02")]
    public void CalendarBoundsFollowMinMaxOptionAndDateOption(string attributes, string? from, string? until)
    {
        var result = Analyzer().Analyze($"<Options><Option name='Дата' {attributes}/></Options>", Today);
        Assert.True(result.CanExecute); Assert.Null(Assert.Single(result.Review).Problem);
        var criterion = Assert.IsType<DocumentDateCriterion>(Assert.Single(result.Criteria));
        Assert.Equal(from, criterion.From?.ToString("yyyy-MM-dd")); Assert.Equal(until, criterion.Until?.ToString("yyyy-MM-dd"));
        Assert.Equal(from is null && until is null, criterion.Missing);
    }

    [Theory]
    [InlineData("<Option name='КодДокумента' value='1, 2'/>")]
    [InlineData("<Option name='КодДокумента' value='01'/>")]
    [InlineData("<Option name='КодДокумента' value='2147483648'/>")]
    [InlineData("<Option name='КодДокумента' value='1); DELETE x;--'/>")]
    [InlineData("<Option name='Дата' min='31.02.2026'/>")]
    [InlineData("<Option name='Дата' max='31.12.9999'/>")]
    [InlineData("<Option name='Дата' min='Today' max='02.10.2026'/>")]
    public void BadCriterionRemainsReviewableWithoutRejectingTheOtherCondition(string bad)
    {
        var result = Analyzer().Analyze($"<Options>{bad}<Option name='КодДокумента' value='1'/></Options>", Today);
        Assert.True(result.CanExecute); Assert.Single(result.Criteria); Assert.Equal(2, result.Review.Count);
        Assert.Contains("Невалидное", result.Review[0].Problem); Assert.Null(result.Review[1].Problem);
        Assert.Contains(bad, result.Normalization.OriginalXml);
    }

    [Fact]
    public void RepairPrecedesValidationAndUnsupportedDoesNotMeanMalformed()
    {
        var result = Analyzer().Analyze("<Options><Option name='Image.Print'/><Option name='КодДокумента' value='1,1' mode='AND'/><Option name='Unknown'/></Options>", Today);
        Assert.Single(result.Normalization.Changes); Assert.Single(result.Review, x => x.Problem is not null);
        Assert.All(result.Review.Where(x => x.Problem is not null), x => Assert.Contains("пока не поддерживается", x.Problem));
        Assert.Single(result.Criteria.OfType<ImageDistributionCriterion>());
        var ids = Assert.Single(result.Criteria.OfType<DocumentIdsCriterion>()); Assert.True(ids.RequireAll); Assert.Equal([1], ids.Ids);
    }

    [Fact]
    public async Task DateAndIdPredicatesComposeWithAndAndUseTheSameSetOperations()
    {
        var store = Store();
        await store.SearchCriteriaAsync(new([new DocumentDateCriterion(Today, Today.AddDays(1))], FoundSearchMode.Replace), default);
        Assert.Equal(1, Assert.Single((await store.ReadAsync(new(), default)).Items).DocumentId);
        await store.SearchCriteriaAsync(new([new DocumentDateCriterion(null, null)], FoundSearchMode.Add), default);
        Assert.Equal([1, 3], (await store.ReadAsync(new(), default)).Items.Select(x => x.DocumentId));
        Assert.Equal(0, (await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1, 3], true)], FoundSearchMode.Intersect), default))!.Count);
        Assert.Equal(1, (await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1, 1], true)], FoundSearchMode.Replace), default))!.Count);
        Assert.Equal(0, (await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([2]), new DocumentDateCriterion(Today, Today.AddDays(1))], FoundSearchMode.Replace), default))!.Count);
        Assert.Equal(0, (await store.SearchCriteriaAsync(new([new DocumentDateCriterion(Today.AddDays(3), Today)], FoundSearchMode.Replace), default))!.Count);
    }

    [Fact]
    public void TypedRequestsCaptureInputAndRejectImplicitUnrestrictedOrExcessiveQueries()
    {
        DocumentCriterion[] source = [new DocumentIdsCriterion([1])]; var request = new FoundCriteriaSearch(source, FoundSearchMode.Replace);
        source[0] = new DocumentIdsCriterion([2]); Assert.Equal([1], ((DocumentIdsCriterion)request.Criteria[0]).Ids);
        Assert.Throws<ArgumentException>(() => new FoundCriteriaSearch([], FoundSearchMode.Replace));
        Assert.Empty(new FoundCriteriaSearch([], FoundSearchMode.Replace, true).Criteria);
        Assert.Throws<ArgumentException>(() => new FoundCriteriaSearch(Enumerable.Repeat(source[0], 129).ToArray(), FoundSearchMode.Replace));
        Assert.Throws<ArgumentException>(() => new DocumentDateCriterion(Today.AddHours(1), null));
    }

    [Fact]
    public async Task BrokenConditionRequiresSeparateConfirmationAndPreservesPreviousResultsUntilThen()
    {
        await using var controller = Controller(Store());
        await controller.SearchAsync("2", FoundSearchMode.Replace);
        await controller.SearchXmlAsync("<Options><Option name='КодДокумента' value='1'/><Option name='Дата' min='oops'/></Options>", FoundSearchMode.Replace);
        Assert.True(controller.CanConfirmXml); Assert.Equal(2, Assert.Single(controller.Items).DocumentId);
        Assert.Contains("БУДЕТ ПРОПУЩЕНО", controller.XmlReview); Assert.Contains("ОСТАЁТСЯ", controller.XmlReview);
        await controller.ConfirmXmlSearchAsync(); Assert.False(controller.CanConfirmXml);
        Assert.Equal(1, Assert.Single(controller.Items).DocumentId); Assert.Contains("Пропущено условий по подтверждению: 1", controller.Status);
    }

    [Fact]
    public async Task EditingOrChangingInputInvalidatesConfirmationAndModeIsCaptured()
    {
        await using var controller = Controller(Store()); await controller.SearchAsync("2", FoundSearchMode.Replace);
        const string xml = "<Options><Option name='КодДокумента' value='1'/><Option name='unknown'/></Options>";
        await controller.SearchXmlAsync(xml, FoundSearchMode.Add); controller.InvalidateXmlReview();
        await controller.ConfirmXmlSearchAsync(); Assert.Equal(2, Assert.Single(controller.Items).DocumentId);
        await controller.SearchXmlAsync(xml, FoundSearchMode.Add);
        await controller.SearchXmlAsync(xml, FoundSearchMode.Intersect); await controller.ConfirmXmlSearchAsync();
        Assert.Empty(controller.Items);
        await controller.SearchXmlAsync(xml, FoundSearchMode.Add); await controller.SearchAsync("3", FoundSearchMode.Replace);
        await controller.ConfirmXmlSearchAsync(); Assert.Equal(3, Assert.Single(controller.Items).DocumentId);
    }

    [Theory]
    [InlineData("<Options/>")]
    [InlineData("<Options><Option name='unknown'/></Options>")]
    public async Task UnrestrictedExecutionRequiresExplicitClearlyWordedConfirmation(string xml)
    {
        await using var controller = Controller(Store());
        await controller.SearchXmlAsync(xml, FoundSearchMode.Replace);
        Assert.Empty(controller.Items); Assert.True(controller.CanConfirmXml); Assert.Contains("БЕЗ ОГРАНИЧЕНИЙ", controller.Status);
        await controller.ConfirmXmlSearchAsync(); Assert.Equal(3, controller.Items.Count);
    }

    [Fact]
    public async Task ValidXmlExecutesDirectlyButMalformedEnvelopeNeverBecomesUnrestricted()
    {
        await using var controller = Controller(Store());
        await controller.SearchXmlAsync("<Options><Option name='КодДокумента' value='1,2'/></Options>", FoundSearchMode.Replace);
        Assert.Equal(2, controller.Items.Count); Assert.False(controller.CanConfirmXml);
        await controller.SearchXmlAsync("<Options><Option", FoundSearchMode.Replace);
        Assert.False(controller.CanConfirmXml); Assert.Contains("XML невалиден", controller.Status);
        await controller.ConfirmXmlSearchAsync(); Assert.Equal(2, controller.Items.Count);
    }

    [Fact]
    public async Task ObsoleteAnalysisCannotPublishAConfirmationAndCloseObservesItsWorker()
    {
        using var analyzer = new PausedAnalyzer(); var controller = Controller(Store(), analyzer);
        var search = controller.SearchXmlAsync("<Options/>", FoundSearchMode.Replace);
        await analyzer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(search, controller.SearchXmlAsync("different", FoundSearchMode.Add));
        controller.InvalidateXmlReview();
        var close = controller.DisposeAsync().AsTask(); Assert.False(close.IsCompleted);
        analyzer.Release.Set(); await search; await close;
        Assert.False(controller.CanConfirmXml); Assert.Empty(controller.Items);
    }

    private sealed class PausedAnalyzer : ISearchXmlAnalyzer, IDisposable
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly ManualResetEventSlim Release = new();
        public SearchXmlAnalysis Analyze(string xml, DateTime today)
        { Entered.SetResult(); if (!Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException(); return Analyzer().Analyze(xml, today); }
        public void Dispose() => Release.Dispose();
    }

    [Fact]
    public async Task EditDuringAnalysisDiscardsItsResultWithoutRequiringWindowClose()
    {
        using var analyzer = new PausedAnalyzer(); await using var controller = Controller(Store(), analyzer);
        var search = controller.SearchXmlAsync("<Options/>", FoundSearchMode.Replace);
        await analyzer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        controller.InvalidateXmlReview(); analyzer.Release.Set(); await search;
        Assert.False(controller.CanConfirmXml); Assert.Empty(controller.Items); Assert.Empty(controller.XmlReview);
        Assert.Contains("XML изменён", controller.Status);
    }

    [Fact]
    public async Task ConfirmationUsesTheReviewedTodayAfterCalendarChanges()
    {
        var clock = new MutableClock();
        await using var controller = new FoundSearchViewModel(new(Store(), NullLogger<FoundSearchService>.Instance), Analyzer(), clock);
        await controller.SearchXmlAsync("<Options><Option name='Дата' min='Today' max='Today'/><Option name='unknown'/></Options>", FoundSearchMode.Replace);
        Assert.True(controller.CanConfirmXml); clock.Current = clock.Current.AddDays(1);
        await controller.ConfirmXmlSearchAsync(); Assert.Equal(1, Assert.Single(controller.Items).DocumentId);
    }

    [Fact]
    public void QueryCapacityFailureDoesNotPresentATruncatedQueryForExecution()
    {
        string xml = "<Options>" + string.Concat(Enumerable.Repeat("<Option name='КодДокумента' value='1'/>", 129)) + "</Options>";
        var result = Analyzer().Analyze(xml, Today);
        Assert.False(result.CanExecute); Assert.Empty(result.Criteria); Assert.Equal(xml, result.Normalization.OriginalXml);
        Assert.Contains("128", result.EnvelopeProblem);
    }

    private sealed class MutableClock : TimeProvider
    {
        internal DateTimeOffset Current = new(Today, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Current;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [Theory]
    [InlineData("ВРаботе", "42", 42)]
    [InlineData("находится в Работе", "42", 42)]
    [InlineData("ВРаботе", "", null)]
    [InlineData("находится в Работе", "", null)]
    [InlineData("ВРаботе", null, null)]
    [InlineData("находится в Работе", null, null)]
    public void WorkAliasPreservesExplicitEmployeeAndLeavesCurrentDynamic(string name, string? value, int? employeeId)
    {
        string xml = $"<Options><Option name='{name}' {(value is null ? "" : $"value='{value}'")} open='true'/></Options>";
        var result = Analyzer().Analyze(xml, Today);
        Assert.Equal(employeeId, Assert.IsType<DocumentWorkCriterion>(Assert.Single(result.Criteria)).EmployeeId);
        Assert.Null(Assert.Single(result.Review).Problem); Assert.Equal(xml, result.Normalization.OriginalXml);
        if (name != "ВРаботе") Assert.Equal("WorkCriterionRenamed", Assert.Single(result.Normalization.Changes).Code);
        Assert.Contains("open=", result.Normalization.Xml);
        Assert.Empty(Analyzer().Analyze(result.Normalization.Xml, Today).Normalization.Changes);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("2147483648")]
    [InlineData("oops")]
    [InlineData("1 OR 1=1")]
    public void InvalidExplicitEmployeeIsNotSilentlyReplacedByCurrent(string value)
    {
        var result = Analyzer().Analyze($"<Options><Option name='находится в Работе' value='{value}'/></Options>", Today);
        Assert.True(result.CanExecute); Assert.Empty(result.Criteria); Assert.NotNull(Assert.Single(result.Review).Problem);
    }

    [Fact]
    public async Task WorkSearchUsesOnlyCapturedVisibleMembershipsAndExplicitOrExecutingEmployee()
    {
        var rows = new[] { new FoundDocument(1, "a", "type", "", null), new FoundDocument(2, "b", "type", "", null), new FoundDocument(3, "c", "type", "", null) };
        (int DocumentId, int EmployeeId)[] memberships = [(1, 7), (2, 42)];
        var store = new SimulatedFoundSearchStore(rows, visibleWork: memberships, currentEmployeeId: 7);
        memberships[0] = (3, 7);
        await using var controller = Controller(store);
        await controller.SearchXmlAsync("<Options><Option name='находится в Работе'/></Options>", FoundSearchMode.Replace);
        Assert.Equal(1, Assert.Single(controller.Items).DocumentId);
        await controller.SearchXmlAsync("<Options><Option name='находится в Работе' value='42'/></Options>", FoundSearchMode.Replace);
        Assert.Equal(2, Assert.Single(controller.Items).DocumentId); Assert.False(controller.CanConfirmXml);
        await controller.SearchXmlAsync("<Options><Option name='ВРаботе' value='999'/></Options>", FoundSearchMode.Replace);
        Assert.Empty(controller.Items);
    }
}
