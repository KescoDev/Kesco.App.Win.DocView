using DocView.Domain;

namespace DocView.Tests;

public sealed class DocumentEditingCheckpointTests
{
    [Fact]
    public void ExactCheckpointPreservesHistoryAndUndoRedoRelativeToSavedContent()
    {
        var page = DocumentEditingStateTests.Page();
        var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        state.Rotate([page.Id], 1);
        var saved = state.Snapshot();
        Assert.True(state.TryCheckpoint(saved.Revision));
        Assert.False(state.IsDirty); Assert.True(state.Snapshot().CanUndo);
        Assert.True(state.Undo()); Assert.True(state.IsDirty);
        Assert.True(state.Redo()); Assert.False(state.IsDirty);
        Assert.Equal(saved.Pages.ToArray(), state.Snapshot().Pages.ToArray());
    }

    [Fact]
    public void PreparedCheckpointKeepsLaterUndoDirtyUntilSavedHistoryPositionReturns()
    {
        var page = DocumentEditingStateTests.Page();
        var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        state.Rotate([page.Id], 1);
        var saved = state.CaptureCheckpoint(); var revision = state.Revision;
        state.Undo(); Assert.False(state.IsDirty);
        Assert.False(state.TryCheckpoint(revision));
        state.AdoptCheckpoint(saved); Assert.True(state.IsDirty);
        Assert.True(state.Redo()); Assert.False(state.IsDirty);
        Assert.Equal(1, state.Snapshot().Pages[0].Transform.QuarterTurns);
    }

    [Fact]
    public void AnotherGraphCannotAdoptCheckpointEvenWithIdenticalPages()
    {
        var page = DocumentEditingStateTests.Page();
        var first = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        var second = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        second.Rotate([page.Id], 1);
        Assert.Throws<ArgumentException>(() => second.AdoptCheckpoint(first.CaptureCheckpoint()));
        Assert.True(second.IsDirty); Assert.True(second.Snapshot().CanUndo);
    }
}
