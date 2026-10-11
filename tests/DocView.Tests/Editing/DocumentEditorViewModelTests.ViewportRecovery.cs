using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task ResizeCauseDoesNotCancelOrRestartUnchangedViewport() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id], editor.Pages[0].Id);
        var entered = Signal(); var release = Signal();
        fixture.Data.BeforeRender = async token =>
        { entered.TrySetResult(); await release.Task.WaitAsync(token); };
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(300, 400, [], Guid.NewGuid());
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        for (int index = 0; index < 10; index++) viewport.SetViewport(300, 400, [], Guid.NewGuid());
        release.TrySetResult();
        await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        Assert.Equal(1, fixture.Data.RenderCalls);
        fixture.Data.BeforeRender = null;
        viewport.SetViewport(400, 500, [], Guid.NewGuid());
        await Until(viewport, () => !viewport.IsWorking && fixture.Data.RenderCalls == 2);
        Assert.Equal(2, fixture.Data.RenderCalls);
    });

    [Fact]
    public Task CompletedFrameReturnsAfterCancelledDifferentPageWithoutRefresh() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id; editor.SetSelection([a], a);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, []); await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        var entered = Signal(); var cancelled = Signal();
        fixture.Data.BeforeRender = async token => { entered.TrySetResult(); try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } finally { cancelled.TrySetResult(); } };
        editor.SetSelection([b], b); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Data.BeforeRender = null; editor.SetSelection([a], a);
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.Page == a);
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new byte[] { 11, 22, 33, 255 }, editor.Frame!.Pixels); Assert.Equal(3, fixture.Data.RenderCalls);
    });

    [Fact]
    public Task RapidSelectionThenSizeAndRevisionPublishLatestFrame() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id;
        editor.SetSelection([a], a);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(300, 400, []); await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        for (int i = 0; i < 6; i++) editor.SetSelection([i % 2 == 0 ? b : a], i % 2 == 0 ? b : a);
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.Page == a);
        int calls = fixture.Data.RenderCalls; var old = editor.CurrentRenderedPage;
        viewport.SetViewport(400, 500, []); await Until(viewport, () => !viewport.IsWorking && fixture.Data.RenderCalls > calls);
        Assert.NotSame(old, editor.CurrentRenderedPage);
        long revision = editor.State!.Graph.Revision;
        await editor.RotateClockwiseCommand.ExecuteAsync();
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.GraphRevision == revision + 1);
        Assert.Equal(a, editor.CurrentRenderedPage!.Page); Assert.Equal(new byte[] { 11, 22, 33, 255 }, editor.Frame!.Pixels);
    });

    [Fact]
    public Task IndependentViewportFrameSurvivesOtherViewportCancellationAndClose() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var first = await fixture.Open(); var second = await fixture.Open();
        first.SetSelection([first.Pages[0].Id]); second.SetSelection([second.Pages[1].Id]);
        await using var a = new EditorViewportLoadCoordinator(first, NullLogger<EditorViewportLoadCoordinator>.Instance);
        await using var b = new EditorViewportLoadCoordinator(second, NullLogger<EditorViewportLoadCoordinator>.Instance);
        a.SetViewport(600, 800, []); b.SetViewport(400, 700, []);
        await Until(a, () => !a.IsWorking && first.Frame is not null); await Until(b, () => !b.IsWorking && second.Frame is not null);
        var saved = second.CurrentRenderedPage; var entered = Signal(); var drained = Signal();
        fixture.Data.BeforeRender = async token => { entered.TrySetResult(); try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } finally { drained.TrySetResult(); } };
        a.SetViewport(300, 400, []); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await a.DisposeAsync(); await first.DisposeAsync(); await drained.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(a.IsWorking); Assert.True(first.IsClosed); Assert.Same(saved, second.CurrentRenderedPage);
    });

    [Fact]
    public Task RefusalSettlesSameIntentButReturningToPageRetries() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); Guid a = editor.Pages[0].Id, b = editor.Pages[1].Id;
        editor.SetSelection([a], a); fixture.Data.BeforeRender = _ => throw new IOException();
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, []); await Until(viewport, () => !viewport.IsWorking && editor.RenderError.Length > 0);
        for (int i = 0; i < 10; i++) viewport.SetViewport(600, 800, []);
        await Task.Factory.StartNew(() => { }, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Current);
        Assert.Equal(1, fixture.Data.RenderCalls);
        fixture.Data.BeforeRender = null; editor.SetSelection([b], b); editor.SetSelection([a], a);
        await Until(viewport, () => !viewport.IsWorking && editor.CurrentRenderedPage?.Page == a);
        Assert.Equal(2, fixture.Data.RenderCalls);
    });
}
