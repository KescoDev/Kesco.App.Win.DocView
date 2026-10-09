using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentLoadPreferenceTests
{
    [Fact]
    public void Defaults_and_cancel_are_detached_and_apply_merges_only_owned_fields_into_latest_layout()
    {
        var original = new WorkspaceLayoutPreference(1, false, SubWindowMessagePlacement: 2, ShowPagesPanel: false)
            { LoadMessagesFirst = true, ShowWebPanel = true, ShowNoteBar = true };
        var draft = new DocumentLoadSettingsDraft(original); draft.Defaults();
        Assert.True(original.LoadMessagesFirst); Assert.Equal(1, original.MessagePlacement);
        var latest = original with { TreeHeight = 300, SideMessageWidth = 250 };
        var value = draft.Build(latest);
        Assert.False(value.LoadMessagesFirst); Assert.False(value.ShowWebPanel); Assert.False(value.ShowNoteBar);
        Assert.Equal(0, value.MessagePlacement); Assert.Equal(0, value.SubWindowMessagePlacement);
        Assert.Equal(300, value.TreeHeight); Assert.Equal(250, value.SideMessageWidth); Assert.False(value.ShowPagesPanel); Assert.False(value.MessagesVisible);
        draft.MainPlacement = 3; Assert.Throws<InvalidDataException>(() => draft.Build(latest));
    }
    [Fact]
    public async Task Old_version1_json_preserves_source_defaults_and_new_fields_roundtrip_with_last_viewport()
    {
        string path = Path.Combine(Path.GetTempPath(), "DocView-B19-load-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await File.WriteAllTextAsync(path, "{\"Version\":1,\"Layout\":{},\"Profiles\":[]}");
            var store = new JsonWorkspaceDisplayStore(path); var old = await store.ReadAsync(default);
            Assert.False(old.Layout.LoadMessagesFirst); Assert.False(old.Layout.ShowWebPanel); Assert.False(old.Layout.ShowNoteBar); Assert.Null(old.LastViewport);
            var next = old with { Layout = old.Layout with { LoadMessagesFirst = true, ShowWebPanel = true, ShowNoteBar = true },
                LastViewport = Saved(), Links = new(1, 1, 7) };
            await store.WriteAsync(next, default); var read = await store.ReadAsync(default);
            Assert.Equal(next.Layout, read.Layout); Assert.Equal(next.LastViewport, read.LastViewport); Assert.Equal(next.Links, read.Links);
            Assert.DoesNotContain("Path", await File.ReadAllTextAsync(path));
        }
        finally { File.Delete(path); }
    }
    [Theory]
    [InlineData(null, false)] [InlineData(false, false)] [InlineData(true, true)]
    public void Known_legacy_boolean_values_keep_source_defaults(bool? value, bool expected)
    {
        var layout = new LegacyWorkspaceLayout(null, null, null, null, null, null)
            { LoadMessagesFirst = value, ShowWebPanel = value, ShowNoteBar = value }.Import().Layout;
        Assert.Equal(expected, layout.LoadMessagesFirst); Assert.Equal(expected, layout.ShowWebPanel); Assert.Equal(expected, layout.ShowNoteBar);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Owned_load_order_is_sequential_and_observes_both_phases(bool first)
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        preview.ApplyLoadPreferences(new() { LoadMessagesFirst = first }); var calls = new List<string>();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Image() { calls.Add("image"); if (!first) { entered.SetResult(); await release.Task; } }
        async Task Messages() { calls.Add("messages"); if (first) { entered.SetResult(); await release.Task; } }
        var operation = preview.RunContentSelectionAsync(Image, Messages, () => true);
        try { await entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); Assert.Single(calls); Assert.False(operation.IsCompleted); }
        finally { release.TrySetResult(); await operation; }
        Assert.Equal(first ? ["messages", "image"] : new[] { "image", "messages" }, calls);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Superseded_selection_does_not_start_second_old_phase(bool first)
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        preview.ApplyLoadPreferences(new() { LoadMessagesFirst = first }); bool current = true; int image = 0, messages = 0;
        Task Image() { image++; current = false; return Task.CompletedTask; }
        Task Messages() { messages++; current = false; return Task.CompletedTask; }
        await preview.RunContentSelectionAsync(Image, Messages, () => current);
        Assert.Equal(first ? 0 : 1, image); Assert.Equal(first ? 1 : 0, messages);
    }
    private static LastImageViewport Saved() => new(1, 10, DocumentViewerContentTests.Image().ModifiedAt.Ticks, 1000, 2, 1, 2000, .25, .75)
        { SavedTicks = DocumentViewerContentTests.Image().SavedAt.Ticks };
    [Fact]
    public async Task Matching_reauthorized_revision_restores_once_without_extra_decode_or_auto_open()
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        preview.ApplyLoadPreferences(new(), Saved()); Assert.Empty(fixture.Render.Requests); Assert.Null(preview.Frame);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.Equal(2, Assert.Single(fixture.Render.Requests).Page); Assert.Equal(1, preview.QuarterTurns);
        Assert.Equal(2000, preview.Resolution); Assert.Equal(new(.25, .75), preview.ScrollPosition);
        await preview.GoToPageAsync("2"); preview.ApplyLoadPreferences(new(), Saved());
        await preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1)); await preview.SelectVariantAsync(DocumentViewerContentTests.Image().Key);
        Assert.Equal(1, preview.PageIndex); Assert.Equal(3, fixture.Render.Requests.Count);
    }
    [Theory]
    [InlineData("document")] [InlineData("image")] [InlineData("revision")] [InlineData("saved")] [InlineData("bytes")] [InlineData("page")]
    public async Task Mismatched_identity_or_revision_never_restores_saved_viewport(string mismatch)
    {
        var fixture = new DocumentViewerContentTests.Fixture(); var saved = Saved();
        saved = mismatch switch { "document" => saved with { DocumentId = 2 }, "image" => saved with { ImageId = 11 },
            "revision" => saved with { ModifiedTicks = saved.ModifiedTicks + 1 }, "saved" => saved with { SavedTicks = saved.SavedTicks + 1 },
            "bytes" => saved with { Bytes = 999 }, _ => saved with { Page = 3 } };
        await using var preview = new PreviewViewModel(fixture.Catalog); preview.ApplyLoadPreferences(new(), saved);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.Equal(0, Assert.Single(fixture.Render.Requests).Page); Assert.Equal(0, preview.QuarterTurns); Assert.Equal(ViewportScrollPosition.Start, preview.ScrollPosition);
    }
    [Fact]
    public async Task Main_capture_excludes_pending_frames_children_and_scroll_does_not_notify_render_subscribers()
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        await using var display = new WorkspaceDisplayViewModel(null, NullLogger.Instance); await display.InitializeAsync();
        using var binding = new PreviewLoadPreferenceBinding(preview, display, true); binding.Initialize();
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.NotNull(display.Current.LastViewport); int notifications = 0; preview.PropertyChanged += (_, _) => notifications++;
        preview.CaptureScroll(new(.3, .7)); Assert.Equal(0, notifications); Assert.Equal(.7, display.Current.LastViewport!.Vertical);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Render.BeforeReturn = _ => { entered.TrySetResult(); return gate.Task; };
        var pending = preview.GoToPageAsync("3");
        try { await entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); Assert.Null(preview.CaptureLastViewport()); Assert.Equal(0, display.Current.LastViewport.Page); }
        finally { gate.TrySetResult(); await pending; }
        Assert.Equal(2, display.Current.LastViewport.Page); binding.Dispose();
        await using var child = new PreviewViewModel(fixture.Catalog); using var childBinding = new PreviewLoadPreferenceBinding(child, display, false);
        childBinding.Initialize(); await child.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.Equal(0, child.PageIndex); child.CaptureScroll(new(.1, .1)); Assert.Equal(2, display.Current.LastViewport.Page);
    }
    [Fact]
    public async Task Web_default_and_explicit_toggle_use_existing_guard_and_keep_eform_only_document_available()
    {
        var fixture = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        preview.ApplyLoadPreferences(new() { ShowWebPanel = true }); int explicitChanges = 0; preview.WebPreferenceConfirmed += (_, _) => explicitChanges++;
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.Empty(fixture.Render.Requests); Assert.Equal(ContentVariantKind.ElectronicData, preview.SelectedVariant!.Value.Kind); Assert.Equal(0, explicitChanges);
        await preview.ToggleWebCommand.ExecuteAsync(); Assert.Equal(DocumentViewerContentTests.Image().Key, preview.SelectedVariant); Assert.Equal(1, explicitChanges);
        preview.ConfigureTransitionGuard(new DenyGuard()); var frame = preview.Frame;
        await preview.ToggleWebCommand.ExecuteAsync(); Assert.Equal(1, explicitChanges); Assert.Same(frame, preview.Frame);
        fixture.Store.Set(new(1, null, true, [])); preview.ApplyLoadPreferences(new());
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.Equal(ContentVariantKind.ElectronicData, preview.SelectedVariant!.Value.Kind); Assert.False(preview.ToggleWebCommand.CanExecute(null));
    }
    [Theory]
    [InlineData("{\"Version\":99}")] [InlineData("{\"Version\":1,\"Layout\":{},\"Profiles\":[],\"LastViewport\":{}}")]
    public async Task Unknown_or_invalid_profile_is_not_overwritten_by_new_preferences(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), "DocView-B19-load-invalid-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await File.WriteAllTextAsync(path, json); byte[] before = await File.ReadAllBytesAsync(path);
            await using var display = new WorkspaceDisplayViewModel(new JsonWorkspaceDisplayStore(path), NullLogger.Instance);
            await display.InitializeAsync(); Assert.False(display.CanPersist);
            display.SetLastViewport(Saved()); display.SetLayout(display.Current.Layout with { ShowNoteBar = true }); await display.DisposeAsync();
            Assert.Equal(before, await File.ReadAllBytesAsync(path));
        }
        finally { File.Delete(path); }
    }
    private sealed class DenyGuard : IContentTransitionGuard
    { public Task<bool> CanLeaveAsync(ContentVariantTransition transition, CancellationToken token) => Task.FromResult(false); }
}
