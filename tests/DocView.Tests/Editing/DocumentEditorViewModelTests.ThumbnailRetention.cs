using DocView.Presentation.Core;
using DocView.Application;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    private sealed class ThumbnailClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        internal void Advance(TimeSpan value) => ticks += value.Ticks;
    }
    [Fact]
    public Task TransientEditorThumbnailRetriesOnlyAfterCooldownAndNewDemand() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); var clock = new ThumbnailClock();
        typeof(DocumentEditorViewModel).GetField("thumbnailClock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(editor, clock);
        var a = editor.Pages[0].Id; int calls = 0;
        fixture.Data.BeforeRender = _ => { calls++; throw new IOException("Controlled sharing/transport refusal"); };
        await editor.SetThumbnailViewportAsync([a]);
        for (int i = 0; i < 50; i++) await editor.SetThumbnailViewportAsync([a]);
        Assert.Equal(1, calls); clock.Advance(TimeSpan.FromSeconds(9)); await editor.SetThumbnailViewportAsync([a]); Assert.Equal(1, calls);
        clock.Advance(TimeSpan.FromSeconds(1)); Assert.Equal(1, calls); // No autonomous timer retry.
        fixture.Data.BeforeRender = _ => { calls++; return Task.CompletedTask; };
        await editor.SetThumbnailViewportAsync([a]); Assert.Equal(2, calls); Assert.NotNull(editor.VisibleThumbnails[0].Frame);
    });
    [Fact]
    public Task ArtifactIntegrityFailureRetiresHealthySiblingAndSurvivesPhysicalEdit() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        var a = editor.Pages[0].Id; var b = editor.Pages[1].Id;
        await editor.SetThumbnailViewportAsync([b]); Assert.NotNull(editor.VisibleThumbnails[0].Frame);
        fixture.Data.BeforeRender = _ => throw new ThumbnailRenderException("IntegrityViolation", null, "Synthetic integrity refusal");
        await editor.SetThumbnailViewportAsync([b, a]); int calls = fixture.Data.RenderCalls;
        Assert.All(editor.VisibleThumbnails, row => { Assert.Null(row.Frame); Assert.NotEmpty(row.Error); }); Assert.NotEmpty(editor.ThumbnailError);
        await editor.SetThumbnailViewportAsync([b]); Assert.Equal(calls, fixture.Data.RenderCalls);
        editor.SetSelection([a], a); await editor.RotateClockwiseCommand.ExecuteAsync(); await Until(editor, () => editor.CanEdit);
        await editor.SetThumbnailViewportAsync([a, b]); Assert.Equal(calls, fixture.Data.RenderCalls);
        var failedArtifact = editor.Pages[0].ArtifactId;
        fixture.Data.BeforeRender = _ => fixture.Data.LastRenderedPage!.ArtifactId == failedArtifact
            ? throw new ThumbnailRenderException("IntegrityViolation", null, "Original synthetic source remains invalid") : Task.CompletedTask;
        await editor.ImportCommand.ExecuteAsync(new EditorImportIntent(new(Guid.NewGuid()), [], null)); await Until(editor, () => editor.CanEdit);
        var imported = editor.Pages.Where(page => page.ArtifactId != failedArtifact).Select(page => page.Id).ToArray();
        Assert.Equal(2, imported.Length); await editor.SetThumbnailViewportAsync(imported);
        Assert.All(editor.VisibleThumbnails, row => Assert.NotNull(row.Frame)); // A new artifact is independent of old failure state.
        fixture.Data.BeforeRender = null;
        await editor.SetThumbnailViewportAsync([a, b], forceRefresh: true); Assert.All(editor.VisibleThumbnails, row => Assert.NotNull(row.Frame));
    });
    [Fact]
    public Task CancelledEditorThumbnailDoesNotBecomePersistentRefusal() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); var a = editor.Pages[0].Id;
        var entered = Signal(); fixture.Data.BeforeRender = async token => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); };
        using var caller = new CancellationTokenSource(); var pending = editor.SetThumbnailViewportAsync([a], caller.Token);
        await entered.Task; caller.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await Until(editor, () => !editor.IsLoadingThumbnails); Assert.Empty(editor.VisibleThumbnails[0].Error);
        fixture.Data.BeforeRender = null; await editor.SetThumbnailViewportAsync([a]); Assert.NotNull(editor.VisibleThumbnails[0].Frame);
    });

    [Fact]
    public Task TerminalEditorThumbnailFailureSurvivesFiftyDemandsAndScrollAwayBack() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id; int failedCalls = 0;
        fixture.Data.BeforeRender = _ =>
        {
            if (fixture.Data.LastRenderedPage!.Id == a) { failedCalls++; throw new ThumbnailRenderException("PageRange", null, "Synthetic page refusal"); }
            return Task.CompletedTask;
        };
        await editor.SetThumbnailViewportAsync([a, b]);
        Assert.Equal(1, failedCalls); Assert.NotEmpty(editor.VisibleThumbnails[0].Error);
        var healthy = editor.VisibleThumbnails[1].Frame; Assert.NotNull(healthy);
        for (int i = 0; i < 50; i++) await editor.SetThumbnailViewportAsync(i % 2 == 0 ? [a] : [a, b]);
        await editor.SetThumbnailViewportAsync([b]); await editor.SetThumbnailViewportAsync([a, b]);
        Assert.Equal(1, failedCalls); Assert.NotEmpty(editor.VisibleThumbnails[0].Error);
        // The overlapping healthy row remains stable; after it leaves the viewport its pixels may be released.
        var ready = editor.VisibleThumbnails[1].Frame;
        await editor.SetThumbnailViewportAsync([a, b]); Assert.Same(ready, editor.VisibleThumbnails[1].Frame);
        await editor.SetThumbnailViewportAsync([a, b], forceRefresh: true);
        Assert.Equal(2, failedCalls); Assert.NotEmpty(editor.VisibleThumbnails[0].Error);
        fixture.Data.BeforeRender = null;
        editor.SetSelection([a], a); await editor.RotateClockwiseCommand.ExecuteAsync();
        await Until(editor, () => editor.CanEdit);
        await editor.SetThumbnailViewportAsync([a, b]); Assert.NotNull(editor.VisibleThumbnails[0].Frame);
    });

    [Fact]
    public Task OuterCoordinatorUpdatesExcludedAndRestoredThumbnailWithoutFullPageDemand() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id;
        editor.SetSelection([a], a); await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, [a, b]); await Until(viewport, () => !viewport.IsWorking && editor.VisibleThumbnails.Count == 2 && editor.VisibleThumbnails.All(r => r.Frame is not null));
        var row = editor.VisibleThumbnails[0]; var healthy = editor.VisibleThumbnails[1].Frame;
        await editor.DeleteCommand.ExecuteAsync(); await Until(viewport, () => !viewport.IsWorking && !row.IsIncluded);
        Assert.Null(row.Frame); Assert.Same(healthy, editor.VisibleThumbnails[1].Frame);
        editor.SetSelection([a], a); await editor.RestoreCommand.ExecuteAsync(); await Until(viewport, () => !viewport.IsWorking && row.IsIncluded && row.Frame is not null);
        Assert.Same(row, editor.VisibleThumbnails[0]); Assert.Same(healthy, editor.VisibleThumbnails[1].Frame);
    });

    [Fact]
    public Task OuterCoordinatorKeepsOverlappingPendingThumbnailAcrossViewportChanges() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id; editor.SetSelection([a], a);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, []); await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        var entered = Signal(); var release = Signal(); CancellationToken reading = default;
        fixture.Data.BeforeRender = async token => { reading = token; entered.TrySetResult(); await release.Task.WaitAsync(token); };
        viewport.SetViewport(600, 800, [a]); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var row = Assert.Single(editor.VisibleThumbnails);
        for (int i = 0; i < 10; i++) viewport.SetViewport(600, 800, i % 2 == 0 ? [a, b] : [a]);
        viewport.SetViewport(600, 800, [a, b]); Assert.False(reading.IsCancellationRequested);
        fixture.Data.BeforeRender = null; release.TrySetResult();
        await Until(viewport, () => !viewport.IsWorking && editor.VisibleThumbnails.Count == 2 && editor.VisibleThumbnails.All(value => value.Frame is not null));
        Assert.Same(row, editor.VisibleThumbnails[0]); Assert.Equal(3, fixture.Data.RenderCalls); // Main once + each base exactly once.
    });

    [Fact]
    public Task SelectionHydrationAndSinglePageEditRetainOtherThumbnailPixels() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id;
        editor.SetSelection([a], a);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, [a, b]);
        await Until(viewport, () => !viewport.IsWorking && editor.VisibleThumbnails.Count == 2 && editor.VisibleThumbnails.All(row => row.Frame is not null));
        var first = editor.VisibleThumbnails[0].Frame; var second = editor.VisibleThumbnails[1].Frame; int calls = fixture.Data.RenderCalls;
        editor.SetSelection([b], b);
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.Page == b && editor.VisibleThumbnails.All(row => row.Frame is not null));
        Assert.Same(first, editor.VisibleThumbnails[0].Frame);
        Assert.Same(second, editor.VisibleThumbnails[1].Frame);
        Assert.Equal(calls + 1, fixture.Data.RenderCalls); // Only full page: layer hydration cannot regenerate either base thumbnail.
        calls = fixture.Data.RenderCalls;
        await editor.RotateClockwiseCommand.ExecuteAsync();
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.GraphRevision == editor.State!.Graph.Revision && editor.VisibleThumbnails.All(row => row.Frame is not null));
        Assert.Same(first, editor.VisibleThumbnails[0].Frame);
        Assert.Equal(calls + 2, fixture.Data.RenderCalls); // One edited thumbnail, not the whole viewport.
        Assert.NotSame(second, editor.VisibleThumbnails[1].Frame);
        Assert.Equal(new[] { 1, 2 }, editor.VisibleThumbnails.Select(row => row.PageNumber));
    });

    [Fact]
    public Task ExplicitThumbnailRefreshDoesNotReusePreviousPixels() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        var pages = editor.Pages.Select(page => page.Id).ToArray();
        await editor.SetThumbnailViewportAsync(pages); int calls = fixture.Data.RenderCalls;
        await editor.SetThumbnailViewportAsync(pages); Assert.Equal(calls, fixture.Data.RenderCalls);
        await editor.SetThumbnailViewportAsync(pages, forceRefresh: true); Assert.Equal(calls + 2, fixture.Data.RenderCalls);
    });

    [Fact]
    public Task OverlappingPendingThumbnailViewportRetainsReadAndStableRows() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id;
        var entered = Signal(); var release = Signal(); CancellationToken reading = default;
        fixture.Data.BeforeRender = async token => { reading = token; entered.TrySetResult(); await release.Task.WaitAsync(token); };
        using var oldCaller = new CancellationTokenSource();
        var first = editor.SetThumbnailViewportAsync([a], oldCaller.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); var row = editor.VisibleThumbnails[0];
        var second = editor.SetThumbnailViewportAsync([a, b]); await first;
        await oldCaller.CancelAsync(); Assert.False(reading.IsCancellationRequested);
        fixture.Data.BeforeRender = null; release.TrySetResult(); await second;
        Assert.Same(row, editor.VisibleThumbnails[0]); Assert.Equal(2, fixture.Data.RenderCalls);
        var pixels = row.Frame; await editor.SetThumbnailViewportAsync([a]);
        Assert.Same(pixels, Assert.Single(editor.VisibleThumbnails).Frame); Assert.Equal(2, fixture.Data.RenderCalls);
    });

    [Fact]
    public Task RemovedPendingThumbnailIsCancelledAndCannotPublishLatePixels() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id; var entered = Signal(); var release = Signal(); CancellationToken reading = default;
        fixture.Data.BeforeRender = async token => { reading = token; entered.TrySetResult(); await release.Task; };
        var first = editor.SetThumbnailViewportAsync([a]); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var removed = editor.VisibleThumbnails[0]; var second = editor.SetThumbnailViewportAsync([b]);
        Assert.True(reading.IsCancellationRequested); fixture.Data.BeforeRender = null; release.TrySetResult();
        await Task.WhenAll(first, second); Assert.Null(removed.Frame); Assert.Equal(b, Assert.Single(editor.VisibleThumbnails).Page); Assert.NotNull(editor.VisibleThumbnails[0].Frame);
    });
}
