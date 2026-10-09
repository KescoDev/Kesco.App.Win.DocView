using System.Globalization;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentLinkPreferenceTests
{
    [Fact]
    public void Existing_two_value_constructor_and_deconstruction_remain_available()
    {
        var value = new WorkspaceDisplayPreferences(new(), []); var (layout, profiles) = value;
        Assert.Same(value.Layout, layout); Assert.Same(value.Profiles, profiles);
        Assert.NotNull(typeof(WorkspaceDisplayPreferences).GetConstructor([typeof(WorkspaceLayoutPreference), typeof(IReadOnlyList<DocumentListProfile>)]));
    }
    [Theory]
    [InlineData(null, null, null, 1, 2, 15)]
    [InlineData(0d, 0d, 0d, 0, 0, 0)]
    [InlineData(1d, 1d, -10d, 1, 1, 0)]
    [InlineData(9d, 3d, 1.5, 1, 2, 15)]
    [InlineData(0.5, -1d, 2147483648d, 1, 2, 15)]
    [InlineData(1d, 2d, 2147483647d, 1, 2, int.MaxValue)]
    public void Original_integer_options_import_independently_with_negative_count_clamp(double? mode, double? sort, double? threshold,
        int expectedMode, int expectedSort, int expectedThreshold) =>
        Assert.Equal(new(expectedMode, expectedSort, expectedThreshold), DocumentLinkDisplayPreference.Import(mode, sort, threshold));

    [Fact]
    public void Draft_cancel_defaults_and_input_validation_do_not_mutate_original_snapshot()
    {
        var original = new DocumentLinkDisplayPreference(0, 0, 22);
        var draft = new DocumentLinkSettingsDraft(original, CultureInfo.GetCultureInfo("et-EE"));
        draft.Sort = 1; draft.Threshold = " 0 "; Assert.True(draft.TryBuild(out var valid)); Assert.Equal(new(0, 1, 0), valid);
        foreach (string invalid in new[] { "-1", "2147483648", "2.5", "bad", "0000000000000" })
        { draft.Threshold = invalid; Assert.False(draft.TryBuild(out _)); }
        draft.Defaults(); Assert.True(draft.TryBuild(out var defaults)); Assert.Equal(new DocumentLinkDisplayPreference(), defaults);
        Assert.Equal(new(0, 0, 22), original); draft.Sort = -1; Assert.False(draft.TryBuild(out _));
        draft.Sort = 2; draft.Threshold = int.MaxValue.ToString(CultureInfo.InvariantCulture);
        Assert.True(draft.TryBuild(out var large)); Assert.Equal(int.MaxValue, large!.TypeGroupingThreshold);
    }

    [Theory]
    [InlineData(2, 2, 15)]
    [InlineData(1, 3, 15)]
    [InlineData(1, 2, -1)]
    public void Invalid_json_settings_are_rejected_before_the_provider(int mode, int sort, int count) =>
        Assert.Throws<InvalidDataException>(() => (WorkspaceDisplayPreferences.Default with { Links = new(mode, sort, count) }).Validate());

    [Fact]
    public async Task Old_json_defaults_and_new_links_roundtrip_preserve_layout_and_columns()
    {
        string path = Temp();
        try
        {
            await File.WriteAllTextAsync(path, "{\"Version\":1,\"Layout\":{},\"Profiles\":[]}");
            var store = new JsonWorkspaceDisplayStore(path); var old = await store.ReadAsync(default); Assert.Null(old.Links);
            var value = old with { Links = new(0, 1, 0), Layout = old.Layout with { ShowPagesPanel = false, SubWindowMessagePlacement = 2 },
                Profiles = [WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work)] };
            await store.WriteAsync(value, default); var actual = await store.ReadAsync(default);
            Assert.Equal(value.Links, actual.Links); Assert.Equal(value.Layout, actual.Layout);
            Assert.Equal(value.Profiles[0].Columns, actual.Profiles[0].Columns);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("{\"Version\":42,\"Layout\":{},\"Profiles\":[]}")]
    [InlineData("{\"Version\":1,\"Layout\":{},\"Profiles\":[],\"Links\":{\"Sort\":9}}")]
    public async Task Future_or_invalid_profile_remains_byte_identical_after_memory_only_link_apply(string json)
    {
        string path = Temp();
        try
        {
            await File.WriteAllTextAsync(path, json); byte[] before = await File.ReadAllBytesAsync(path);
            await using (var display = new WorkspaceDisplayViewModel(new JsonWorkspaceDisplayStore(path), NullLogger.Instance))
            {
                await display.InitializeAsync(); Assert.False(display.CanPersist);
                display.SetLinkPreferences(new(0, 0, 0)); display.SetLayout(display.Current.Layout with { ShowPagesPanel = false });
                Assert.Equal(new(0, 0, 0), display.Current.Links);
            }
            Assert.Equal(before, await File.ReadAllBytesAsync(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Closed_local_owner_does_not_replace_preferences()
    {
        var display = new WorkspaceDisplayViewModel(null, NullLogger.Instance); await display.InitializeAsync();
        display.SetLinkPreferences(new(0, 0, 2)); await display.DisposeAsync(); display.SetLinkPreferences(new(1, 2, 15));
        Assert.Equal(new(0, 0, 2), display.Current.Links);
    }

    [Fact]
    public async Task Already_created_popup_retains_snapshot_future_popup_and_explicit_override_use_their_own_settings()
    {
        using var store = new SimulatedCatalogStore([CatalogWorkflowTests.Doc(1), CatalogWorkflowTests.Doc(2), CatalogWorkflowTests.Doc(3)],
            [new(10, null, "Тип 10")], CatalogWorkflowTests.Lookups(), new(1, CatalogGrouping.None))
        { LinkFacts = [new(11, 2, 1, null, 4), new(12, 3, 1, null, 2)] };
        await using var catalog = new CatalogViewModel(CatalogWorkflowTests.Browser(store));
        var context = new CatalogDocumentContext(CatalogPath.Root, new(1, CatalogGrouping.None));
        await using var previous = catalog.CreateLinkPopup(context, 1);
        catalog.ConfigureLinkDisplayPreferences(new(0, 0, 0));
        await using var future = catalog.CreateLinkPopup(context, 1);
        await using var explicitOverride = catalog.CreateLinkPopup(context, 1, new(0, 1));
        Assert.False(previous.CanManualOrder); Assert.True(future.CanManualOrder); Assert.False(explicitOverride.CanManualOrder);
        await previous.LoadAsync(); await future.LoadAsync(); await explicitOverride.LoadAsync();
        Assert.All(Assert.Single(previous.Roots).Children, node => Assert.Equal(DocumentLinkNodeKind.Document, node.Item!.Key.Kind));
        var type = Assert.Single(Assert.Single(future.Roots).Children);
        Assert.Equal(DocumentLinkNodeKind.Type, type.Item!.Key.Kind); await future.ExpandAsync(type);
        Assert.Equal(new[] { 12, 11 }, type.Children.Select(x => x.Item!.Key.Id));
        Assert.True(catalog.LinkDisplayPreferences.TypeGroupingThreshold == 0); Assert.Null(catalog.Preferences);
    }
    private static string Temp() => Path.Combine(Path.GetTempPath(), "DocView-B19-link-profile-" + Guid.NewGuid().ToString("N") + ".json");
}
