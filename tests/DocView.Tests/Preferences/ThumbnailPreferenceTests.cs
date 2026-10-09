using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ThumbnailPreferenceTests
{
    private static readonly PageFrame Frame = new(3, 1, 1, [0, 0, 0, 255], 0);
    private static readonly DocumentDetails Details = new(10, "Synthetic", "PDF", "1", null, "", 0, 1, default, default);
    private static PreviewViewModel Preview(Renderer renderer) => new(new DocumentPreview(new Catalog(), renderer, NullLogger<DocumentPreview>.Instance));

    [Theory]
    [InlineData(null, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Legacy_visibility_import_preserves_false_and_missing_source_default(bool? stored, bool expected) =>
        Assert.Equal(expected, new LegacyWorkspaceLayout(null, null, null, null, null, null, ShowPagesPanel: stored).Import().Layout.ShowPagesPanel);

    [Fact]
    public async Task Old_json_defaults_true_and_false_roundtrips_without_losing_other_preferences()
    {
        string path = Path.Combine(Path.GetTempPath(), "DocView-B19-thumb-profile-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await File.WriteAllTextAsync(path, "{\"Version\":1,\"Layout\":{},\"Profiles\":[]}");
            var store = new JsonWorkspaceDisplayStore(path); var old = await store.ReadAsync(default);
            Assert.True(old.Layout.ShowPagesPanel);
            var value = old with { Layout = old.Layout with { ShowPagesPanel = false, SubWindowMessagePlacement = 2 },
                Profiles = [WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work)] };
            await store.WriteAsync(value, default); var restored = await store.ReadAsync(default);
            Assert.Equal(value.Layout, restored.Layout); Assert.Equal(value.Profiles[0].Columns, restored.Profiles[0].Columns);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Two_open_views_remain_independent_future_view_adopts_confirmed_default_without_reads_or_render()
    {
        var store = new Store(); await using var display = new WorkspaceDisplayViewModel(store, NullLogger.Instance);
        await display.InitializeAsync(); var renderer1 = new Renderer(); var renderer2 = new Renderer();
        await using var first = Preview(renderer1); await using var second = Preview(renderer2);
        using var firstBinding = new ThumbnailPreferenceBinding(first, display); using var secondBinding = new ThumbnailPreferenceBinding(second, display);
        firstBinding.Initialize(); secondBinding.Initialize(); Assert.Empty(store.Writes);
        await first.SelectDocumentAsync(new(1), Details); await second.SelectDocumentAsync(new(1), Details);
        var firstFrame = first.Frame; var secondFrame = second.Frame;
        await first.ToggleThumbnailsCommand.ExecuteAsync(); Assert.False(first.ThumbnailsVisible); Assert.True(second.ThumbnailsVisible);
        Assert.False(display.Current.Layout.ShowPagesPanel); firstBinding.Initialize(); secondBinding.Initialize();
        Assert.True(second.ThumbnailsVisible); Assert.Same(firstFrame, first.Frame); Assert.Same(secondFrame, second.Frame);
        Assert.Equal(1, renderer1.Calls); Assert.Equal(1, renderer2.Calls); Assert.Equal(1, store.Reads);
        var futureRenderer = new Renderer(); await using var future = Preview(futureRenderer);
        using var futureBinding = new ThumbnailPreferenceBinding(future, display); futureBinding.Initialize();
        Assert.False(future.ThumbnailsVisible); Assert.Null(future.Frame); Assert.False(future.HasImageContext); Assert.Equal(0, futureRenderer.Calls);
        await display.DisposeAsync(); Assert.False(store.Writes.Last().Layout.ShowPagesPanel);
    }

    [Fact]
    public async Task Visibility_init_during_ignored_cancellation_decode_does_not_cancel_or_replace_full_frame()
    {
        var renderer = new Renderer { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var preview = Preview(renderer);
        await using var display = new WorkspaceDisplayViewModel(new Store { Current = new(new(ShowPagesPanel: false), []) }, NullLogger.Instance);
        await display.InitializeAsync(); var decoding = preview.SelectDocumentAsync(new(1), Details);
        try
        {
            using var binding = new ThumbnailPreferenceBinding(preview, display); binding.Initialize();
            Assert.False(preview.ThumbnailsVisible); Assert.True(preview.IsBusy); Assert.False(renderer.Token.IsCancellationRequested);
            Assert.Equal(1, renderer.Calls); renderer.Pending.SetResult(Frame); await decoding;
            Assert.Same(Frame, preview.Frame); Assert.Equal(1, renderer.Calls); Assert.Equal(0, preview.PageIndex);
        }
        finally { renderer.Pending.TrySetResult(Frame); await decoding; }
    }

    [Fact]
    public async Task Corrupt_profile_remains_byte_identical_and_closed_binding_cannot_change_owner()
    {
        string path = Path.Combine(Path.GetTempPath(), "DocView-B19-thumb-invalid-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await File.WriteAllTextAsync(path, "{\"Version\":99}"); byte[] before = await File.ReadAllBytesAsync(path);
            await using var display = new WorkspaceDisplayViewModel(new JsonWorkspaceDisplayStore(path), NullLogger.Instance);
            await display.InitializeAsync(); Assert.False(display.CanPersist);
            await using var preview = Preview(new Renderer()); using var binding = new ThumbnailPreferenceBinding(preview, display);
            binding.Initialize(); preview.ApplyThumbnailPreference(false); Assert.False(display.Current.Layout.ShowPagesPanel);
            binding.Dispose(); preview.ApplyThumbnailPreference(true); Assert.False(display.Current.Layout.ShowPagesPanel);
            await display.DisposeAsync(); Assert.Equal(before, await File.ReadAllBytesAsync(path));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Parent_shutdown_predicate_prevents_late_visibility_capture()
    {
        await using var display = new WorkspaceDisplayViewModel(null, NullLogger.Instance);
        await display.InitializeAsync(); await using var preview = Preview(new Renderer()); bool closing = false;
        using var binding = new ThumbnailPreferenceBinding(preview, display, () => !closing);
        binding.Initialize(); closing = true; preview.ApplyThumbnailPreference(false);
        Assert.True(display.Current.Layout.ShowPagesPanel); Assert.False(preview.ThumbnailsVisible);
    }
    private sealed class Store : IWorkspaceDisplayStore
    {
        internal WorkspaceDisplayPreferences Current = WorkspaceDisplayPreferences.Default;
        internal int Reads; internal readonly List<WorkspaceDisplayPreferences> Writes = [];
        public Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token) { Reads++; return Task.FromResult(Current); }
        public Task WriteAsync(WorkspaceDisplayPreferences value, CancellationToken token) { Writes.Add(value); return Task.CompletedTask; }
    }
    private sealed class Catalog : IDocumentImageCatalog
    {
        public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int documentId, int pageIndex, CancellationToken token) =>
            Task.FromResult<DocumentImage?>(new(1, documentId, "PDF", 3, ["C:\\synthetic"], 0));
    }
    private sealed class Renderer : IImagePageRenderer
    {
        internal int Calls; internal CancellationToken Token; internal TaskCompletionSource<PageFrame>? Pending;
        public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        { Calls++; Token = token; return Pending?.Task ?? Task.FromResult(Frame); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
