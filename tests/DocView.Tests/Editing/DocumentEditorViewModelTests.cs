using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task NavigationNeverMutatesDraftAndRejectsInvalidPageNumber() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        var first = editor.Pages[0].Id; var second = editor.Pages[1].Id;
        editor.SetSelection([first], first);
        await editor.NavigateCommand.ExecuteAsync(EditorPageNavigation.Next);
        Assert.Equal(second, editor.ActivePage!.Id); Assert.Equal(2, editor.CurrentPageNumber);
        editor.PageNumber = "0"; await editor.GoToPageCommand.ExecuteAsync();
        Assert.Equal(second, editor.ActivePage.Id); Assert.Contains("номер", editor.Status);
        editor.PageNumber = "1"; await editor.GoToPageCommand.ExecuteAsync();
        Assert.Equal(first, editor.ActivePage.Id); Assert.False(editor.IsDirty);
        Assert.Equal(0, editor.State!.Graph.Revision); Assert.Equal(0, fixture.Data.RenderCalls);
        Assert.Equal(0, fixture.Data.AnnotationCalls);
    });

    [Fact]
    public Task TwoViewsShareHistoryButKeepIndependentActivePages() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var first = await fixture.Open(); var second = await fixture.Open();
        first.SetSelection([first.Pages[0].Id]); second.SetSelection([second.Pages[1].Id]);
        await first.RotateClockwiseCommand.ExecuteAsync();
        await Until(second, () => second.State!.Graph.Revision == 1 && second.CanEdit);
        Assert.Equal(1, second.Pages[0].Transform.QuarterTurns); Assert.Equal(second.Pages[1].Id, second.ActivePage!.Id);
        await second.UndoCommand.ExecuteAsync(); await Until(first, () => !first.IsDirty && first.CanEdit);
        Assert.All(first.Pages, page => Assert.Equal(0, page.Transform.QuarterTurns));
        Assert.Equal(first.Pages[0].Id, first.ActivePage!.Id); Assert.Equal(1, fixture.Data.SourceCalls);
    });

    [Fact]
    public Task SelectionChangeRejectsLatePixelsFromPreviousPage() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]);
        var entered = Signal(); var release = Signal();
        fixture.Data.BeforeRender = async token => { entered.TrySetResult(); await release.Task.WaitAsync(token); };
        var render = editor.LoadActivePageAsync(600, 800);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        editor.SetSelection([editor.Pages[1].Id]); release.TrySetResult(); await render;
        Assert.Null(editor.Frame); Assert.False(editor.IsRendering);
        fixture.Data.BeforeRender = null; await editor.LoadActivePageAsync(400, 700);
        Assert.NotNull(editor.Frame); Assert.Equal(editor.Pages[1].Id, editor.CurrentRenderedPage!.Page);
    });

    [Fact]
    public Task ThumbnailViewportLoadsOnlyRequestedIncludedPages() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Assert.Equal(0, fixture.Data.RenderCalls);
        var first = editor.Pages[0].Id; var second = editor.Pages[1].Id;
        await editor.SetThumbnailViewportAsync([second]);
        Assert.Equal(1, fixture.Data.RenderCalls); Assert.Single(editor.VisibleThumbnails);
        Assert.Equal(second, editor.VisibleThumbnails[0].Page); Assert.NotNull(editor.VisibleThumbnails[0].Frame);
        editor.SetSelection([first]); await editor.DeleteCommand.ExecuteAsync();
        // The owner notification can already own the newer projection; wait for that publication before requesting its viewport.
        await Until(editor, () => editor.CanEdit && editor.FindPage(first)?.IsIncluded == false);
        int before = fixture.Data.RenderCalls; await editor.SetThumbnailViewportAsync([first]);
        Assert.Equal(before, fixture.Data.RenderCalls); Assert.False(editor.VisibleThumbnails[0].IsIncluded);
        Assert.Null(editor.VisibleThumbnails[0].Frame);
        await editor.SetThumbnailViewportAsync([]); Assert.Empty(editor.VisibleThumbnails);
    });

    [Fact]
    public Task ViewportDoesNotRenderBeforeDemandAndCoalescesResizeBurst() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]);
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        Assert.Equal(0, fixture.Data.RenderCalls); Assert.Equal(0, fixture.Data.AnnotationCalls);
        // All resize events arrive in one serialized UI turn; the capacity-one queue must consume the latest.
        viewport.SetViewport(300, 400, []); viewport.SetViewport(450, 600, []); viewport.SetViewport(600, 800, []);
        await Until(viewport, () => !viewport.IsWorking && editor.Frame is not null);
        Assert.Equal(1, fixture.Data.RenderCalls); Assert.Equal(1, fixture.Data.AnnotationCalls);
        Assert.Empty(editor.VisibleThumbnails);
        viewport.SetViewport(600, 800, [editor.Pages[1].Id]);
        await Until(viewport, () => !viewport.IsWorking && editor.VisibleThumbnails.Count == 1 && editor.VisibleThumbnails[0].Frame is not null);
        Assert.Equal(2, fixture.Data.RenderCalls); // The still-current active frame is not decoded again.
    });

    [Fact]
    public Task ViewportFailureNeedsExplicitRefreshAndDisposeCancelsPendingRender() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]); fixture.Data.BeforeRender = _ => throw new IOException("synthetic failure");
        await using var viewport = new EditorViewportLoadCoordinator(editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, []);
        await Until(viewport, () => !viewport.IsWorking && editor.RenderError.Length > 0);
        int attempts = fixture.Data.RenderCalls; Assert.Equal(1, attempts);
        viewport.SetViewport(600, 800, []);
        // Queue a presentation-context barrier, not a timer, then verify unchanged demand caused no retry.
        await Task.Factory.StartNew(() => { }, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Current);
        Assert.Equal(attempts, fixture.Data.RenderCalls);
        var entered = Signal(); var cancelled = Signal();
        fixture.Data.BeforeRender = async token =>
        {
            entered.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            finally { cancelled.TrySetResult(); }
        };
        viewport.Refresh(); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await viewport.DisposeAsync(); await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(viewport.IsWorking); Assert.False(editor.IsRendering); Assert.Null(editor.Frame);
    });

    [Fact]
    public Task NoteVisibilityIsLocalAndDoesNotRemoveContentOrAddHistory() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await AddNote(editor); var note = Assert.Single(editor.VisibleAnnotations); long revision = editor.State!.Graph.Revision;
        Assert.Equal("synthetic-author", note.Group);
        editor.SelectAnnotation(note.Id); editor.SetAnnotationView(new(EditingAnnotationViewMode.Hidden));
        Assert.Empty(editor.VisibleAnnotations); Assert.Null(editor.SelectedAnnotation);
        Assert.Equal(revision, editor.State.Graph.Revision); Assert.True(editor.IsDirty);
        editor.SetAnnotationView(new(EditingAnnotationViewMode.All)); Assert.Equal(note, Assert.Single(editor.VisibleAnnotations));
        await editor.UndoCommand.ExecuteAsync(); Assert.Empty(editor.VisibleAnnotations); Assert.False(editor.IsDirty);
    });

    [Fact]
    public Task NoteMoveIsOneUndoAndAnObsoleteDragCannotCommit() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); await AddNote(editor);
        await editor.LoadActivePageAsync(600, 800); long revision = editor.State!.Graph.Revision;
        using var gesture = new EditorAnnotationInteractionViewModel(editor);
        Assert.True(gesture.Begin(new(150, 150))); Assert.True(gesture.Update(new(170, 180)));
        Assert.Equal(new EditingRectangle(120, 130, 200, 100), gesture.SourceBounds);
        Assert.Equal(revision, editor.State!.Graph.Revision); // Pointer motion is a local outline until mouse-up.
        var intent = Assert.IsType<EditorAnnotationMove>(gesture.End(new(170, 180)));
        await editor.MoveAnnotationCommand.ExecuteAsync(intent);
        Assert.Equal(new EditingRectangle(120, 130, 200, 100), Assert.Single(editor.VisibleAnnotations).Bounds);
        await editor.UndoCommand.ExecuteAsync(); Assert.Equal(new EditingRectangle(100, 100, 200, 100), Assert.Single(editor.VisibleAnnotations).Bounds);
        await editor.LoadActivePageAsync(600, 800); Assert.True(gesture.Begin(new(150, 150)));
        await editor.RotateClockwiseCommand.ExecuteAsync();
        Assert.False(gesture.IsDragging); Assert.Null(gesture.End(new(170, 180))); Assert.Null(gesture.MoveIntent);
    });

    private static async Task AddNote(DocumentEditorViewModel editor)
    {
        editor.SetSelection([editor.Pages[0].Id]); await editor.InspectAnnotationsCommand.ExecuteAsync();
        long revision = editor.State!.Graph.Revision; Assert.False(editor.IsDirty);
        var intent = editor.CreateAnnotationIntent(EditingAnnotationKind.Note, new(100, 100, 200, 100),
            new(0xff000000, 0xffffff00, 1, new("Arial", 10)), "synthetic note");
        await editor.AddAnnotationCommand.ExecuteAsync(intent);
        Assert.Equal(revision + 1, editor.State!.Graph.Revision);
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Emulates one UI execution context without WPF or a busy-waiting dispatcher thread.</summary>
    private static async Task Serialized(Func<Task> action)
    {
        var scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1);
        try
        {
            await Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.None,
                scheduler.ExclusiveScheduler).Unwrap().WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally { scheduler.Complete(); await scheduler.Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
    }

    private static async Task Until(INotifyPropertyChanged source, Func<bool> complete)
    {
        var changed = Signal();
        void Observe(object? sender, PropertyChangedEventArgs args) { if (complete()) changed.TrySetResult(); }
        source.PropertyChanged += Observe;
        try { if (!complete()) await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { source.PropertyChanged -= Observe; }
    }

    private sealed class Fixture : IAsyncDisposable, IEditingDraftInteraction
    {
        internal readonly EditingFixture Data = new();
        private readonly DocumentEditingOwnerRegistry registry;
        private readonly DocumentEditingHostService host;
        private readonly List<DocumentEditorViewModel> editors = [];
        internal Fixture()
        {
            registry = new(Data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            host = new(registry, this, NullLogger<DocumentEditingHostService>.Instance);
        }
        internal async Task<DocumentEditorViewModel> Open()
        {
            var lease = await host.AcquireAsync(new(Data.Origin, Data.Image), default);
            var editor = new DocumentEditorViewModel(lease, NullLogger<DocumentEditorViewModel>.Instance); editors.Add(editor);
            await Until(editor, () => editor.CanEdit); return editor;
        }
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
        public async ValueTask DisposeAsync()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            Assert.True((await host.PrepareShutdownAsync(deadline.Token)).Allowed);
            foreach (var editor in editors) await editor.DisposeAsync();
            await host.DisposeAsync(); await registry.DisposeAsync();
        }
    }
}
