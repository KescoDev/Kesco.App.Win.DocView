using DocView.Domain;
using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task LeaveDeadlineDoesNotAbandonAcceptedImportOrReleaseItsOwner() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        var entered = Signal(); var release = Signal();
        fixture.Data.BeforeImport = async token => { entered.TrySetResult(); await release.Task.WaitAsync(token); };
        var import = editor.ImportCommand.ExecuteAsync(new EditorImportIntent(new(Guid.NewGuid()), [], null));
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); using var close = new CancellationTokenSource();
            var leaving = editor.PrepareLeaveAsync(EditingLeaveReason.WindowClose, close.Token); close.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => leaving.WaitAsync(TimeSpan.FromSeconds(1)));
            Assert.False(editor.IsClosed); Assert.False(import.IsCompleted); Assert.False(fixture.Data.Leases[0].Disposed);
        }
        finally { release.TrySetResult(); await import.WaitAsync(TimeSpan.FromSeconds(5)); }
        Assert.True(editor.IsDirty); Assert.True(editor.CanEdit); Assert.Equal(4, editor.Pages.Count);
    });

    [Fact]
    public Task GroupDialogUsesCurrentAuthorWithoutChangingPersistedOutputOrHistory() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); await AddNote(editor);
        long revision = editor.State!.Graph.Revision;
        await using var groups = new EditorAnnotationGroupsViewModel(editor, fixture.Data, NullLogger<EditorAnnotationGroupsViewModel>.Instance);
        groups.Mode = EditingAnnotationViewMode.CurrentGroup; Assert.False(groups.CanConfirm);
        await groups.LoadCommand.ExecuteAsync(); Assert.True(groups.CanConfirm);
        Assert.True(groups.TryAccept(out var intent)); Assert.Equal("synthetic-author", intent!.View.CurrentGroup);
        Assert.True(editor.TryApplyAnnotationView(intent)); Assert.Single(editor.VisibleAnnotations);
        Assert.Equal(revision, editor.State.Graph.Revision); Assert.Equal(EditingAnnotationOutput.Keep, editor.ActivePage!.AnnotationOutput);
        await editor.RotateClockwiseCommand.ExecuteAsync(); Assert.False(editor.TryApplyAnnotationView(intent));
    });

    [Fact]
    public Task NoteEdgeResizeCommitsOnceAndUndoRestoresExactBounds() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open(); await AddNote(editor);
        await editor.LoadActivePageAsync(600, 800); long revision = editor.State!.Graph.Revision;
        using var gesture = new EditorAnnotationInteractionViewModel(editor);
        Assert.True(gesture.Begin(new(299, 150))); Assert.Equal(EditorAnnotationBorder.Right, gesture.DisplayBorder);
        Assert.True(gesture.Update(new(319, 150))); Assert.Equal(revision, editor.State.Graph.Revision);
        var intent = Assert.IsType<EditorAnnotationMove>(gesture.End(new(319, 150)));
        await editor.MoveAnnotationCommand.ExecuteAsync(intent);
        Assert.Equal(new EditingRectangle(100, 100, 220, 100), Assert.Single(editor.VisibleAnnotations).Bounds);
        await editor.UndoCommand.ExecuteAsync(); Assert.Equal(new EditingRectangle(100, 100, 200, 100), Assert.Single(editor.VisibleAnnotations).Bounds);
    });

    [Fact]
    public Task OutputDialogPreservesCapturedTargetsAndUncheckedValuesAsOneUndo() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]); var first = editor.Pages[0].Id;
        using var dialog = new EditorOutputOptionsDialogViewModel(editor,
            editor.CaptureOutputOptions(new(Color: EditingColorMode.Grayscale, Format: EditingOutputFormat.Tiff), false));
        dialog.Format = false;
        editor.SetSelection([editor.Pages[1].Id]); // Selection changes must not silently recapture the Apply target.
        Assert.True(dialog.TryAccept(out var intent)); Assert.False(editor.IsDirty);
        Assert.Equal(first, Assert.Single(intent!.Pages)); Assert.Null(intent.Options.Format);
        Assert.False(dialog.TryAccept(out _));
        await editor.ApplyOutputOptionsCommand.ExecuteAsync(intent);
        Assert.Equal(EditingColorMode.Grayscale, editor.Pages[0].Color);
        Assert.Equal(EditingColorMode.Preserve, editor.Pages[1].Color);
        Assert.Equal(EditingOutputFormat.Pdf, editor.State!.Graph.Format);
        await editor.UndoCommand.ExecuteAsync(); Assert.False(editor.IsDirty);
        Assert.All(editor.Pages, page => Assert.Equal(EditingColorMode.Preserve, page.Color));
    });

    [Fact]
    public Task EmptyCancelledAndStaleOutputDialogsNeverChangeTheGraph() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        var capture = editor.CaptureOutputOptions(new(Format: EditingOutputFormat.Tiff), true);
        using (var empty = new EditorOutputOptionsDialogViewModel(editor, capture))
        { empty.Format = false; Assert.False(empty.CanConfirm); Assert.False(empty.TryAccept(out _)); }
        Assert.False(editor.IsDirty);
        using var stale = new EditorOutputOptionsDialogViewModel(editor, capture);
        editor.SetSelection([editor.Pages[0].Id]); await editor.RotateClockwiseCommand.ExecuteAsync();
        Assert.False(stale.CanConfirm); Assert.False(stale.TryAccept(out _));
        Assert.Equal(EditingOutputFormat.Pdf, editor.State!.Graph.Format);
    });

    [Fact]
    public Task AnnotationDialogRejectsInvalidTextAndOnlyAcceptedCommandMutates() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]); await editor.InspectAnnotationsCommand.ExecuteAsync();
        long baseline = editor.State!.Graph.Revision;
        using var dialog = EditorAnnotationDialogViewModel.Create(editor, EditingAnnotationKind.Note, new(20, 30, 200, 100));
        dialog.Text = "invalid\0text"; Assert.False(dialog.CanConfirm); Assert.False(dialog.TryAccept(out _));
        dialog.Text = "Заметка\r\nвторая строка"; Assert.True(dialog.CanConfirm);
        Assert.True(dialog.TryAccept(out var intent)); Assert.Equal(baseline, editor.State.Graph.Revision);
        Assert.False(dialog.TryAccept(out _));
        await editor.AddAnnotationCommand.ExecuteAsync(intent!);
        Assert.Equal("Заметка\r\nвторая строка", Assert.Single(editor.VisibleAnnotations).Text);
        await editor.UndoCommand.ExecuteAsync(); Assert.False(editor.IsDirty); Assert.Empty(editor.VisibleAnnotations);
    });

    [Fact]
    public Task CancelledOrObsoleteAnnotationDialogDropsDetachedDraft() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]); await editor.InspectAnnotationsCommand.ExecuteAsync();
        using (var cancelled = EditorAnnotationDialogViewModel.Create(editor, EditingAnnotationKind.Note, new(20, 30, 200, 100)))
        { cancelled.Text = "discarded"; cancelled.Cancel(); Assert.Null(cancelled.Draft); Assert.False(cancelled.TryAccept(out _)); }
        Assert.False(editor.IsDirty); Assert.Empty(editor.VisibleAnnotations);
        using var stale = EditorAnnotationDialogViewModel.Create(editor, EditingAnnotationKind.Note, new(20, 30, 200, 100));
        stale.Text = "obsolete"; await editor.RotateClockwiseCommand.ExecuteAsync();
        Assert.Null(stale.Draft); Assert.False(stale.TryAccept(out _)); Assert.Empty(editor.VisibleAnnotations);
    });
}
