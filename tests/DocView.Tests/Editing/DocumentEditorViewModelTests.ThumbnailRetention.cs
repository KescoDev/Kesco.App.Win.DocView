using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task SelectionHydrationAndSinglePageEditRetainOtherThumbnailPixels() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id;
        editor.SetSelection([a], a);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, [a, b]);
        await Until(viewport, () => !viewport.IsWorking && editor.VisibleThumbnails.Count == 2 && editor.VisibleThumbnails.All(row => row.Frame is not null));
        var first = editor.VisibleThumbnails[0].Frame; int calls = fixture.Data.RenderCalls;
        editor.SetSelection([b], b);
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.Page == b && editor.VisibleThumbnails.All(row => row.Frame is not null));
        Assert.Same(first, editor.VisibleThumbnails[0].Frame);
        Assert.Equal(calls + 2, fixture.Data.RenderCalls); // Full page and that page's newly hydrated layer only.
        calls = fixture.Data.RenderCalls;
        await editor.RotateClockwiseCommand.ExecuteAsync();
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.GraphRevision == editor.State!.Graph.Revision && editor.VisibleThumbnails.All(row => row.Frame is not null));
        Assert.Same(first, editor.VisibleThumbnails[0].Frame);
        Assert.Equal(calls + 2, fixture.Data.RenderCalls); // One edited thumbnail, not the whole viewport.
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
}
