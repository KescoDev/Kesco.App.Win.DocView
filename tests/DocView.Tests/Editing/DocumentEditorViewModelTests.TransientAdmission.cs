using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task CooldownExpiryDuringNeighborReadDoesNotReopenBlockedPageInSamePass() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.ImportCommand.ExecuteAsync(new EditorImportIntent(new(Guid.NewGuid()), [], null)); await Until(editor, () => editor.CanEdit);
        var ids = editor.Pages.Take(3).Select(page => page.Id).ToArray(); var attempts = new List<Guid>(); var clock = new ThumbnailClock();
        typeof(DocumentEditorViewModel).GetField("thumbnailClock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(editor, clock);
        fixture.Data.BeforeRender = _ =>
        {
            var id = fixture.Data.LastRenderedPage!.Id; attempts.Add(id); clock.Advance(TimeSpan.FromSeconds(12));
            if (attempts.Count > 8) throw new NotSupportedException("Finite regression circuit breaker");
            if (id != ids[2]) throw new IOException("Controlled slow refusal"); return Task.CompletedTask;
        };
        await editor.SetThumbnailViewportAsync([ids[0]]);
        // A is still cooling at admission; B's12s cannot automatically reopen A in this pass.
        await editor.SetThumbnailViewportAsync(ids).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ids, attempts); Assert.NotNull(editor.VisibleThumbnails[2].Frame); Assert.False(editor.IsLoadingThumbnails);
        await editor.SetThumbnailViewportAsync(ids).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ids.Concat(ids.Take(2)), attempts); Assert.False(editor.IsLoadingThumbnails);
    });

    [Fact]
    public Task FreshDemandDoesNotCountAlreadyCancelledReadAsRetainedAttempt() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); var id = editor.Pages[0].Id;
        var entered = Signal(); var release = Signal();
        fixture.Data.BeforeRender = async _ => { entered.TrySetResult(); await release.Task; };
        using var caller = new CancellationTokenSource(); var first = editor.SetThumbnailViewportAsync([id], caller.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        var next = editor.SetThumbnailViewportAsync([id]); fixture.Data.BeforeRender = null; release.TrySetResult();
        await next.WaitAsync(TimeSpan.FromSeconds(5)); Assert.NotNull(editor.VisibleThumbnails[0].Frame);
        Assert.False(editor.IsLoadingThumbnails); Assert.Equal(2, fixture.Data.RenderCalls);
    });

    [Fact]
    public Task InternalReconciliationCannotRestartExpiredTransientThumbnailAttempts() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.ImportCommand.ExecuteAsync(new EditorImportIntent(new(Guid.NewGuid()), [], null)); await Until(editor, () => editor.CanEdit);
        var ids = editor.Pages.Take(3).Select(page => page.Id).ToArray(); var clock = new ThumbnailClock();
        typeof(DocumentEditorViewModel).GetField("thumbnailClock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(editor, clock);
        editor.SetSelection([ids[0]], ids[0]);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, []); await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        fixture.Data.BeforeRender = _ =>
        {
            clock.Advance(TimeSpan.FromSeconds(12));
            if (editor.ThumbnailExecuteCount > 12) throw new NotSupportedException("Finite regression circuit breaker");
            if (fixture.Data.LastRenderedPage!.Id != ids[2]) throw new IOException("Controlled slow refusal");
            return Task.CompletedTask;
        };
        viewport.SetViewport(600, 800, ids); await Until(viewport, () => !viewport.IsWorking && editor.VisibleThumbnails.Count == 3);
        Assert.Equal(3, editor.ThumbnailExecuteCount); var healthy = editor.VisibleThumbnails[2].Frame; Assert.NotNull(healthy);
        clock.Advance(TimeSpan.FromMinutes(1));
        await editor.OutputCommand.ExecuteAsync(DocView.Domain.EditingOutputFormat.Tiff);
        await Until(viewport, () => !viewport.IsWorking && editor.CanEdit && editor.RenderError.Length > 0);
        Assert.Equal(3, editor.ThumbnailExecuteCount); // Changed graph revision is not another external intent.
        editor.SetAnnotationView(new(DocView.Domain.EditingAnnotationViewMode.Hidden));
        await Until(viewport, () => !viewport.IsWorking && editor.RenderError.Length > 0); viewport.SetViewport(600, 800, ids);
        await Until(viewport, () => !viewport.IsWorking); Assert.Equal(3, editor.ThumbnailExecuteCount);
        viewport.SetViewport(601, 800, ids); await Until(viewport, () => !viewport.IsWorking && editor.ThumbnailExecuteCount >= 5);
        Assert.Equal(5, editor.ThumbnailExecuteCount); Assert.Same(healthy, editor.VisibleThumbnails[2].Frame);
        viewport.Refresh(); await Until(viewport, () => !viewport.IsWorking && editor.ThumbnailExecuteCount >= 8);
        Assert.Equal(8, editor.ThumbnailExecuteCount); // Two refused pages plus explicitly refreshed healthy page, once each.
    });

    [Fact]
    public Task ThreeSlowFailuresAllowHealthyTailAndSettleEveryDemand() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.ImportCommand.ExecuteAsync(new EditorImportIntent(new(Guid.NewGuid()), [], null)); await Until(editor, () => editor.CanEdit);
        var ids = editor.Pages.Select(page => page.Id).ToArray(); var attempts = new List<Guid>(); var clock = new ThumbnailClock();
        typeof(DocumentEditorViewModel).GetField("thumbnailClock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(editor, clock);
        fixture.Data.BeforeRender = _ =>
        {
            var id = fixture.Data.LastRenderedPage!.Id; attempts.Add(id); clock.Advance(TimeSpan.FromSeconds(12));
            if (attempts.Count > 12) throw new NotSupportedException("Finite regression circuit breaker");
            if (id != ids[3]) throw new IOException("Controlled slow refusal"); return Task.CompletedTask;
        };
        await editor.SetThumbnailViewportAsync(ids).WaitAsync(TimeSpan.FromSeconds(5)); Assert.Equal(ids, attempts);
        Assert.False(editor.IsLoadingThumbnails); Assert.NotNull(editor.VisibleThumbnails[3].Frame);
        clock.Advance(TimeSpan.FromSeconds(12));
        await editor.SetThumbnailViewportAsync(ids).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ids.Concat(ids.Take(3)), attempts); Assert.False(editor.IsLoadingThumbnails);
    });

    [Fact]
    public Task NewOverlappingDemandCountsRetainedSlowReadAsItsSingleAttempt() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.ImportCommand.ExecuteAsync(new EditorImportIntent(new(Guid.NewGuid()), [], null)); await Until(editor, () => editor.CanEdit);
        var ids = editor.Pages.Take(3).Select(page => page.Id).ToArray(); var attempts = new List<Guid>(); var clock = new ThumbnailClock();
        typeof(DocumentEditorViewModel).GetField("thumbnailClock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(editor, clock);
        var entered = Signal(); var release = Signal(); CancellationToken reading = default;
        fixture.Data.BeforeRender = async token =>
        {
            var id = fixture.Data.LastRenderedPage!.Id; attempts.Add(id); reading = token;
            if (attempts.Count == 1) { entered.TrySetResult(); await release.Task.WaitAsync(token); }
            clock.Advance(TimeSpan.FromSeconds(12));
            if (attempts.Count > 8) throw new NotSupportedException("Finite regression circuit breaker");
            if (id != ids[2]) throw new IOException("Controlled slow refusal");
        };
        var first = editor.SetThumbnailViewportAsync([ids[0]]); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var expanded = editor.SetThumbnailViewportAsync(ids); await first; Assert.False(reading.IsCancellationRequested);
        release.TrySetResult(); await expanded.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ids, attempts); Assert.False(editor.IsLoadingThumbnails); Assert.NotNull(editor.VisibleThumbnails[2].Frame);
    });

    [Fact]
    public Task SlowTransientNeighborsCannotStarveHealthyPageInsideOneDemand() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.ImportCommand.ExecuteAsync(new EditorImportIntent(new(Guid.NewGuid()), [], null));
        await Until(editor, () => editor.CanEdit);
        var ids = editor.Pages.Take(3).Select(page => page.Id).ToArray(); var attempts = new List<Guid>();
        var clock = new ThumbnailClock();
        typeof(DocumentEditorViewModel).GetField("thumbnailClock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(editor, clock);
        fixture.Data.BeforeRender = _ =>
        {
            Guid id = fixture.Data.LastRenderedPage!.Id; attempts.Add(id); clock.Advance(TimeSpan.FromSeconds(12));
            // After eight requests the circuit breaker settles each remaining artifact, never an unbounded loop.
            if (attempts.Count > 8) throw new NotSupportedException("Finite regression circuit breaker");
            if (id != ids[2]) throw new IOException("Controlled slow transient refusal");
            return Task.CompletedTask;
        };
        await editor.SetThumbnailViewportAsync(ids).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(ids.SequenceEqual(attempts), $"Attempts={attempts.Count}; A={attempts.Count(id => id == ids[0])}; B={attempts.Count(id => id == ids[1])}; C={attempts.Count(id => id == ids[2])}; expected A=B=C=1; healthyFrame={editor.VisibleThumbnails[2].Frame is not null}");
        Assert.False(editor.IsLoadingThumbnails);
        Assert.NotEmpty(editor.VisibleThumbnails[0].Error); Assert.NotEmpty(editor.VisibleThumbnails[1].Error);
        var healthy = editor.VisibleThumbnails[2].Frame; Assert.NotNull(healthy);
        clock.Advance(TimeSpan.FromMinutes(1)); Assert.Equal(3, attempts.Count); // Elapsed time cannot restart a settled pump.
        await editor.SetThumbnailViewportAsync(ids).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { ids[0], ids[1], ids[2], ids[0], ids[1] }, attempts);
        Assert.Same(healthy, editor.VisibleThumbnails[2].Frame); Assert.False(editor.IsLoadingThumbnails);
    });
}
