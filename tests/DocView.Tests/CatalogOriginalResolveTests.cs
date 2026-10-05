using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Source SavedAt/hint decision and portable adoption of verified original filter changes, without WPF or SQL.</summary>
public sealed class CatalogOriginalResolveTests
{
    [Fact]
    public async Task CatalogHintChecksSavedAtWithoutResettingFilterEvenWhenBusinessDateIsCurrent()
    {
        var prefs = new CatalogPreferences(1, CatalogGrouping.None, documentDateFilter: 1);
        var doc = CatalogWorkflowTests.Doc(1, date: new(2026, 10, 1)) with { SavedAt = new(2000, 1, 1) };
        using var store = Store(prefs, doc);
        var result = await CatalogWorkflowTests.Browser(store).ResolveAsync(1, CatalogPath.Root, prefs, default);
        Assert.Null(result.Path); Assert.Null(result.ReconciledSession); Assert.Equal(prefs, (await store.ReadSessionAsync(default))!.Preferences);
    }

    [Fact]
    public async Task ResolveUsesSavedAtAndDoesNotAddTheListsBusinessDatePredicate()
    {
        var prefs = new CatalogPreferences(1, CatalogGrouping.None, documentDateFilter: 1);
        var doc = CatalogWorkflowTests.Doc(1, date: new(2000, 1, 1)) with { SavedAt = new(2026, 10, 1) };
        using var store = Store(prefs, doc); var browser = CatalogWorkflowTests.Browser(store);
        Assert.Equal(CatalogPath.Root, (await browser.ResolveAsync(1, CatalogPath.Root, prefs, default)).Path);
        Assert.Empty((await browser.DocumentsAsync(CatalogPath.Root, prefs, new(), default)).Items);
    }

    [Fact]
    public async Task UnknownSavedAtRefusesBeforeChangingSimulatorSettingsInsteadOfGuessingFromImages()
    {
        var prefs = new CatalogPreferences(1, CatalogGrouping.None, documentDateFilter: 1);
        using var store = Store(prefs, CatalogWorkflowTests.Doc(1));
        var error = await Assert.ThrowsAsync<CatalogAccessException>(() => CatalogWorkflowTests.Browser(store).ResolveOriginalAsync(1, new("stand:return-context"), prefs, default));
        Assert.False(error.CommitOutcomeUnknown); Assert.Equal(prefs, (await store.ReadSessionAsync(default))!.Preferences);
    }

    [Fact]
    public async Task PortableViewAdoptsVerifiedSourceFilterResetBeforePublishingItsCardAndLazyRoot()
    {
        var prefs = new CatalogPreferences(1, CatalogGrouping.None, documentDateFilter: 1);
        var doc = CatalogWorkflowTests.Doc(1, date: new(2000, 1, 1)) with { SavedAt = new(2000, 1, 1) };
        using var store = Store(prefs, doc); await using var model = new CatalogViewModel(CatalogWorkflowTests.Browser(store));
        await model.RefreshAsync(); Assert.Empty(model.Documents);
        await model.GoToOriginalDocumentAsync(1, new("stand:return-context"));
        Assert.Equal(0, model.Preferences!.DocumentDateFilter); Assert.Equal(1, model.Details!.DocumentId);
        Assert.Single(model.Documents); Assert.False(Assert.Single(model.Roots).Loaded); Assert.False(model.RequiresReconciliation);
        Assert.Equal(new CatalogDocumentContext(CatalogPath.Root, model.Preferences), model.ReadContext);
        Assert.False(model.CanGoBack); Assert.Equal(0, (await store.ReadSessionAsync(default))!.Preferences!.DocumentDateFilter);
    }

    [Fact]
    public void CapturedHintRemainsUnchangedAndDefaultFormattingCannotDiscloseIt()
    {
        var hint = new CatalogResolutionHint("stand:captured context");
        Assert.Equal("stand:captured context", hint.Value); Assert.Null(hint.CatalogPath);
        Assert.Equal(nameof(CatalogResolutionHint), hint.ToString());
        Assert.Throws<ArgumentException>(() => new CatalogResolutionHint(new string('x', 51)));
        Assert.Throws<ArgumentException>(() => new CatalogResolutionHint("|\\X:1"));
    }

    [Fact]
    public async Task PersonChooserKeepsExplicitPersonForTypeThenPersonGrouping()
    {
        var prefs = new CatalogPreferences(1, CatalogGrouping.TypePerson);
        using var store = new SimulatedCatalogStore([CatalogWorkflowTests.Doc(1, people: [1, 2, 3])], [new(10, null, "Тип")], CatalogWorkflowTests.Lookups(), prefs);
        await using var model = new CatalogViewModel(CatalogWorkflowTests.Browser(store));
        await model.RefreshAsync(); await model.GoToDocumentAsync(1, 3);
        Assert.Equal("|\\T:10\\L:3", model.Path.Value); Assert.Equal(1, model.Details!.DocumentId);
    }

    private static SimulatedCatalogStore Store(CatalogPreferences prefs, SimulatedCatalogDocument doc) =>
        new([doc], [], CatalogWorkflowTests.Lookups(), prefs, time: new FixedTime());
    private sealed class FixedTime : TimeProvider
    { public override DateTimeOffset GetUtcNow() => new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero); }
}
