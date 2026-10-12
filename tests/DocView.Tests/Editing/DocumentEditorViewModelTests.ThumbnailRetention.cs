using DocView.Presentation.Core;
using DocView.Application;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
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
