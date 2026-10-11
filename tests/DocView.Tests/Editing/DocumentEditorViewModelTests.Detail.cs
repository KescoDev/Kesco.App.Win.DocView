using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using System.Reflection;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task DuplicateStatePublicationWaitsForBlockedProjectionBeforeReportingCompletion() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        var type = typeof(DocumentEditorViewModel);
        var slot = (LatestOperation)type.GetField("projectionSlot", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(editor)!;
        var gate = (SemaphoreSlim)typeof(LatestOperation).GetField("gate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(slot)!;
        var version = (long)type.GetField("requestedVersion", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(editor)! + 1;
        var change = new DocumentEditingChange(version, editor.State!, false);
        var apply = type.GetMethod("ApplyAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        await gate.WaitAsync(); Task? first = null, duplicate = null;
        try
        {
            first = (Task)apply.Invoke(editor, [change])!;
            duplicate = (Task)apply.Invoke(editor, [change])!;
            Assert.False(first.IsCompleted); Assert.False(duplicate.IsCompleted);
        }
        finally { gate.Release(); }
        await Task.WhenAll(first!, duplicate!).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(editor.IsBusy);
    });

    [Fact]
    public Task CloseObservesCancellationIgnoringDetailAndNeverPublishesItsLateFrame() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id], editor.Pages[0].Id);
        await editor.LoadActivePageAsync(300, 400);
        var region = new EditorDetailViewport(new(10, 20, 100, 150), new(20, 40, 200, 300), 100, 150);
        var entered = Signal(); var release = Signal(); var cancelled = Signal();
        fixture.Data.BeforeRender = async token =>
        {
            using var registration = token.Register(() => cancelled.TrySetResult());
            entered.TrySetResult(); await release.Task;
        };
        editor.SetDetailViewport(region);
        var detail = editor.LoadDetailAsync(region, default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var close = editor.DisposeAsync().AsTask();
        try
        {
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(close.IsCompleted); Assert.Null(editor.CurrentRenderedDetail);
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(detail, close).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(editor.IsClosed); Assert.Null(editor.CurrentRenderedDetail);
    });

    [Fact]
    public Task DirtyCloseRefusalDoesNotDisposeDetailSlotAndExplicitLeaveCanRetry() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id], editor.Pages[0].Id);
        await editor.RotateClockwiseCommand.ExecuteAsync(); Assert.True(editor.IsDirty);
        await Assert.ThrowsAsync<DocumentContentException>(() => editor.DisposeAsync().AsTask());
        Assert.False(editor.IsClosed);
        await editor.LoadActivePageAsync(300, 400);
        var region = new EditorDetailViewport(new(10, 20, 100, 150), new(20, 40, 200, 300), 100, 150);
        editor.SetDetailViewport(region); await editor.LoadDetailAsync(region, default);
        Assert.NotNull(editor.CurrentRenderedDetail);
        Assert.True(await editor.PrepareLeaveAsync(EditingLeaveReason.Navigation, default));
        await editor.DisposeAsync(); Assert.Null(editor.CurrentRenderedDetail);
    });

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
