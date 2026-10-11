using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task FailedDetailKeepsOverviewAndSettlesUntilExplicitRetry() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id], editor.Pages[0].Id);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(300, 400, []); await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        var overview = editor.Frame;
        var region = new EditorDetailViewport(new(10, 20, 100, 150), new(20, 40, 200, 300), 100, 150);
        fixture.Data.BeforeRender = _ => throw new IOException("Private source failure must not appear in UI");
        viewport.SetViewport(300, 400, [], detailViewport: region);
        await Until(viewport, () => !viewport.IsWorking && editor.DetailError.Length > 0);
        Assert.Same(overview, editor.Frame); Assert.Null(editor.CurrentRenderedDetail);
        Assert.DoesNotContain("Private source", editor.DetailError);
        int calls = fixture.Data.RenderCalls;
        viewport.SetViewport(300, 400, [], detailViewport: region);
        Assert.False(viewport.IsWorking); Assert.Equal(calls, fixture.Data.RenderCalls);
        fixture.Data.BeforeRender = null; viewport.Refresh();
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedDetail is not null);
        Assert.Empty(editor.DetailError);
    });

    [Fact]
    public Task DetailIsSourceDerivedRetainsOverviewAndCannotReturnAfterSelectionOrCancellation() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id], editor.Pages[0].Id);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(300, 400, []); await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        var overview = editor.Frame; long revision = editor.State!.Graph.Revision; var crop = editor.ActivePage!.Crop;
        var a = new EditorDetailViewport(new(10, 20, 100, 150), new(20, 40, 200, 300), 100, 150);
        viewport.SetViewport(300, 400, [], detailViewport: a);
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedDetail is not null);
        Assert.Same(overview, editor.Frame); Assert.Equal(a.Source, editor.CurrentRenderedDetail!.SourceRegion);
        Assert.Equal(a.Source, fixture.Data.LastRenderedPage!.Crop); Assert.Equal(revision, editor.State!.Graph.Revision);
        Assert.Equal(crop, editor.ActivePage!.Crop); Assert.False(editor.State.Graph.IsDirty);
        var entered = Signal(); fixture.Data.BeforeRender = async token => { entered.TrySetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, token); };
        var b = a with { Source = new EditingRectangle(110, 20, 100, 150) };
        viewport.SetViewport(300, 400, [], detailViewport: b); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(editor.CurrentRenderedDetail); Assert.Same(overview, editor.Frame);
        fixture.Data.BeforeRender = null; viewport.SetViewport(300, 400, [], detailViewport: a);
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedDetail?.SourceRegion == a.Source);
        editor.SetSelection([editor.Pages[1].Id], editor.Pages[1].Id);
        Assert.Null(editor.CurrentRenderedDetail);
    });
}
