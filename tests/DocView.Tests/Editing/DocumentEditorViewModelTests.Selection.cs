using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed partial class DocumentEditorViewModelTests
{
    [Fact]
    public Task PreparedReceiptStatusSurvivesPassiveStatePublicationAndExpiresAfterUndo() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]); await editor.RotateClockwiseCommand.ExecuteAsync();
        await Until(editor, () => editor.CanEdit);
        await editor.PrepareOutputCommand.ExecuteAsync();
        Assert.NotNull(editor.PreparedOutput); Assert.Contains("Файл подготовлен", editor.Status); Assert.True(editor.IsDirty);
        await editor.RevalidateAsync(default); await Until(editor, () => editor.CanEdit);
        Assert.NotNull(editor.PreparedOutput); Assert.Contains("Файл подготовлен", editor.Status);
        await editor.UndoCommand.ExecuteAsync(); await Until(editor, () => editor.CanEdit);
        Assert.Null(editor.PreparedOutput); Assert.DoesNotContain("Файл подготовлен", editor.Status); Assert.False(editor.IsDirty);
    });

    [Fact]
    public Task LegacyRangeInputClipsAndDeduplicatesWithoutChangingActivePageOrHistory() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        var active = editor.ActivePage!.Id; long revision = editor.State!.Graph.Revision;
        Assert.True(editor.TrySelectPageRanges("1,1-9223372036854775807,2,99"));
        Assert.Equal(2, editor.SelectedPages.Count); Assert.Equal("1-2", editor.GetSelectedPageRanges());
        Assert.Equal(active, editor.ActivePage!.Id); Assert.Equal(revision, editor.State.Graph.Revision);
        Assert.False(editor.IsDirty);
        Assert.True(editor.TrySelectPageRanges("1-3-2")); Assert.Equal("1-2", editor.GetSelectedPageRanges());
        editor.SelectIncludedPages(true); Assert.Empty(editor.SelectedPages); Assert.Equal(active, editor.ActivePage.Id);
        editor.SelectIncludedPages(); Assert.Equal(2, editor.SelectedPages.Count);
        Assert.True(editor.TrySelectPageRanges("")); Assert.Empty(editor.SelectedPages);
    });

    [Fact]
    public Task InvalidRangeInputRetainsSelectionAndExcludedPagesHaveNoRangeOrdinal() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        Assert.True(editor.TrySelectPageRanges("2")); var selected = Assert.Single(editor.SelectedPages);
        Assert.False(editor.TrySelectPageRanges("1,x")); Assert.Equal(selected, Assert.Single(editor.SelectedPages));
        Assert.False(editor.TrySelectPageRanges(new string('1', 65537))); Assert.Equal(selected, Assert.Single(editor.SelectedPages));
        await editor.DeleteCommand.ExecuteAsync();
        Assert.True(editor.TrySelectPageRanges("1-99"));
        Assert.Equal("1", editor.GetSelectedPageRanges()); Assert.NotEqual(selected, Assert.Single(editor.SelectedPages));
    });

    [Fact]
    public Task SingleApplyDialogSwitchesOnlyBetweenOriginallyCapturedScopes() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        editor.SetSelection([editor.Pages[0].Id]); var original = editor.Pages[0].Id;
        var selected = editor.CaptureOutputOptions(new(Color: EditingColorMode.Grayscale), false);
        var all = editor.CaptureOutputOptions(selected.Options, true);
        using var dialog = new EditorOutputOptionsDialogViewModel(editor, selected, all);
        Assert.True(dialog.CanChooseAllPages);
        editor.SetSelection([editor.Pages[1].Id]); dialog.ApplyToAll = true; dialog.ApplyToAll = false;
        Assert.True(dialog.TryAccept(out var one)); Assert.Equal(original, Assert.Single(one!.Pages));
        using var full = new EditorOutputOptionsDialogViewModel(editor, selected, all) { ApplyToAll = true };
        Assert.True(full.TryAccept(out var both)); Assert.Equal(all.Pages, both!.Pages);
        using var stale = new EditorOutputOptionsDialogViewModel(editor, selected, all) { ApplyToAll = true };
        await editor.RotateClockwiseCommand.ExecuteAsync(); Assert.False(stale.TryAccept(out _));
    });

    [Fact]
    public Task ReverseFragmentPreservesPdfFractionsAndCreatesOneUndoOnlyOnCrop() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.LoadActivePageAsync(600, 800);
        using var selection = new EditorPageSelectionViewModel(editor);
        long revision = editor.State!.Graph.Revision;
        var original = editor.ActivePage!.Crop;
        Assert.True(selection.Begin(new(220.75, 150.5)));
        Assert.True(selection.End(new(40.25, 30.5)));
        var expected = new EditingRectangle(40.25, 30.5, 180.5, 120);
        Assert.Equal(expected, selection.SourceSelection);
        Assert.Equal(revision, editor.State.Graph.Revision);
        Assert.False(editor.IsDirty);
        Assert.True(selection.CanCrop);
        await editor.CropCommand.ExecuteAsync(selection.CropIntent);
        Assert.Equal(expected, editor.ActivePage!.Crop);
        Assert.Equal(revision + 1, editor.State!.Graph.Revision);
        Assert.Null(selection.CropIntent);
        await editor.UndoCommand.ExecuteAsync();
        Assert.Equal(original, editor.ActivePage!.Crop);
        Assert.False(editor.IsDirty);
        await editor.RedoCommand.ExecuteAsync();
        Assert.Equal(expected, editor.ActivePage!.Crop);
    });

    [Fact]
    public Task CancelledAndZeroAreaFragmentsNeverMutateDraftOrCreateHistory() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.LoadActivePageAsync(600, 800);
        using var selection = new EditorPageSelectionViewModel(editor);
        long revision = editor.State!.Graph.Revision;
        Assert.True(selection.Begin(new(50, 50)));
        Assert.True(selection.Update(new(250, 250)));
        selection.Clear();
        Assert.False(selection.IsSelecting); Assert.Null(selection.CropIntent);
        Assert.True(selection.Begin(new(50, 50)));
        Assert.False(selection.End(new(50, 50)));
        Assert.False(selection.CanCrop);
        selection.Clear();
        Assert.Equal(revision, editor.State.Graph.Revision);
        Assert.False(editor.IsDirty); Assert.False(editor.UndoCommand.CanExecute(null));
        Assert.NotNull(editor.Frame); Assert.True(editor.CanEdit);
    });

    [Fact]
    public Task FragmentClampsOutsideEndpointAndCannotSurvivePageNavigation() => Serialized(async () =>
    {
        await using var fixture = new Fixture(); var editor = await fixture.Open();
        await editor.LoadActivePageAsync(600, 800);
        using var selection = new EditorPageSelectionViewModel(editor);
        Assert.False(selection.Begin(new(-1, 10)));
        Assert.True(selection.Begin(new(50, 50)));
        Assert.True(selection.End(new(900, 1000)));
        Assert.Equal(new EditingRectangle(50, 50, 550, 750), selection.SourceSelection);
        var captured = selection.CropIntent;
        Assert.NotNull(captured);
        await editor.NavigateCommand.ExecuteAsync(EditorPageNavigation.Next);
        Assert.Null(selection.SourceSelection); Assert.Null(selection.CropIntent);
        Assert.False(editor.CropCommand.CanExecute(captured));
        Assert.False(editor.IsDirty);
    });
}
