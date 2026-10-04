using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Tests;

public sealed class DocumentEditingStateTests
{
    internal static EditingPage Page(int index = 0, Guid? artifact = null, bool pdf = false)
    {
        var geometry = new EditingPageGeometry(600, 800, pdf ? 72 : 200, pdf ? 72 : 300,
            pdf ? EditingCoordinateSpace.PdfPoints : EditingCoordinateSpace.Pixels);
        return new(Guid.NewGuid(), artifact ?? Guid.NewGuid(), index, geometry, new(0), geometry.Bounds);
    }

    [Fact]
    public void BatchRotationIsOneUndoAndPreservesSourceIdentityAndDensity()
    {
        var pages = new[] { Page(), Page(1), Page(2) }; var state = new DocumentEditingState(pages, EditingOutputFormat.Tiff);
        Assert.True(state.Rotate([pages[0].Id, pages[2].Id], -1));
        var changed = state.Snapshot(); Assert.Equal(1, changed.Revision); Assert.True(changed.IsDirty);
        Assert.Equal(new[] { 3, 0, 3 }, changed.Pages.Select(page => page.Transform.QuarterTurns));
        Assert.Equal(pages.Select(page => page.SourcePageIndex), changed.Pages.Select(page => page.SourcePageIndex));
        Assert.Equal(pages.Select(page => page.Geometry), changed.Pages.Select(page => page.Geometry));
        Assert.True(state.Undo()); Assert.Equal(pages, state.Snapshot().Pages.ToArray()); Assert.False(state.IsDirty);
        Assert.True(state.Redo()); Assert.Equal(changed.Pages.ToArray(), state.Snapshot().Pages.ToArray()); Assert.True(state.IsDirty);
    }

    [Fact]
    public void BadLastBatchTargetCannotPartiallyChangePagesOrHistory()
    {
        var page = Page(); var state = new DocumentEditingState([page], EditingOutputFormat.Pdf);
        Assert.Throws<ArgumentException>(() => state.Rotate([page.Id, Guid.NewGuid()], 1));
        Assert.Throws<ArgumentException>(() => state.Rotate([page.Id, page.Id], 1));
        Assert.Equal(0, state.Revision); Assert.False(state.IsDirty); Assert.False(state.Undo()); Assert.Equal(page, state.Snapshot().Pages[0]);
    }

    [Fact]
    public void NoOpRetainsRedoBranchAndDoesNotAdvanceRevision()
    {
        var page = Page(); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        state.Rotate([page.Id], 1); state.Undo(); long revision = state.Revision;
        Assert.False(state.Rotate([page.Id], 4)); Assert.False(state.Uncrop([page.Id]));
        Assert.False(state.SetOutputFormat(EditingOutputFormat.Tiff)); Assert.Equal(revision, state.Revision);
        Assert.True(state.Redo()); Assert.Equal(1, state.Snapshot().Pages[0].Transform.QuarterTurns);
    }

    [Fact]
    public void EmptyIncludedGraphIsReversibleWithoutLosingSources()
    {
        var pages = new[] { Page(), Page(1) }; var state = new DocumentEditingState(pages, EditingOutputFormat.Tiff);
        state.Delete(pages.Select(page => page.Id)); Assert.All(state.Snapshot().Pages, page => Assert.False(page.IsIncluded));
        Assert.Equal(2, state.ReferencedArtifacts().Count);
        Assert.Throws<ArgumentException>(() => state.FlipHorizontal([pages[0].Id]));
        state.Restore([pages[1].Id]); Assert.Equal(new[] { false, true }, state.Snapshot().Pages.Select(page => page.IsIncluded));
        state.Undo(); Assert.All(state.Snapshot().Pages, page => Assert.False(page.IsIncluded));
        state.Undo(); Assert.Equal(pages, state.Snapshot().Pages.ToArray()); Assert.False(state.IsDirty);
    }

    [Fact]
    public void ShiftSkipsExcludedPageButKeepsItsStoredPosition()
    {
        var pages = new[] { Page(), Page(1), Page(2) }; var state = new DocumentEditingState(pages, EditingOutputFormat.Pdf);
        state.Delete([pages[1].Id]); Assert.True(state.Shift(pages[0].Id, 1));
        Assert.Equal(new[] { pages[2].Id, pages[1].Id, pages[0].Id }, state.Snapshot().Pages.Select(page => page.Id));
        state.Undo(); state.Restore([pages[1].Id]); Assert.Equal(pages, state.Snapshot().Pages.ToArray());
    }

    [Fact]
    public void ImportedArtifactIsKeptForRedoAndReleasedFromReferencesWhenBranchChanges()
    {
        var original = Page(); var imported = Page(12); var state = new DocumentEditingState([original], EditingOutputFormat.Pdf);
        state.Insert([imported], original.Id); Assert.Equal(imported.Id, state.Snapshot().Pages[0].Id);
        state.Undo(); Assert.Single(state.Snapshot().Pages); Assert.Contains(imported.ArtifactId, state.ReferencedArtifacts());
        state.Redo(); Assert.Equal(imported, state.Snapshot().Pages[0]); state.Undo(); state.FlipVertical([original.Id]);
        Assert.False(state.Redo()); Assert.DoesNotContain(imported.ArtifactId, state.ReferencedArtifacts());
    }

    [Fact]
    public void HistoryEvictionNeverMarksAStillModifiedDocumentClean()
    {
        var page = Page(); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff, maximumActions: 2);
        state.Rotate([page.Id], 1); state.FlipHorizontal([page.Id]); state.FlipVertical([page.Id]);
        Assert.True(state.Snapshot().HistoryTruncated); Assert.True(state.Undo()); Assert.True(state.Undo()); Assert.False(state.Undo());
        Assert.True(state.IsDirty); Assert.Equal(1, state.Snapshot().Pages[0].Transform.QuarterTurns);
    }

    [Fact]
    public void CheckedOutputSettingsAndFormatFormOneAtomicUndo()
    {
        var pages = new[] { Page(), Page(1) }; var state = new DocumentEditingState(pages, EditingOutputFormat.Tiff);
        var options = new EditingOutputOptions(EditingColorMode.Grayscale, EditingAnnotationOutput.Remove, EditingStampOutput.Remove, EditingOutputFormat.Pdf);
        Assert.Throws<ArgumentException>(() => state.ApplyOutputOptions([pages[0].Id, Guid.NewGuid()], options));
        Assert.Equal(0, state.Revision); Assert.Equal(EditingOutputFormat.Tiff, state.Snapshot().Format);
        Assert.True(state.ApplyOutputOptions(pages.Select(page => page.Id), options)); Assert.Equal(1, state.Revision);
        Assert.All(state.Snapshot().Pages, page => { Assert.Equal(EditingColorMode.Grayscale, page.Color); Assert.Equal(EditingAnnotationOutput.Remove, page.AnnotationOutput); });
        state.Undo(); Assert.Equal(pages, state.Snapshot().Pages.ToArray()); Assert.Equal(EditingOutputFormat.Tiff, state.Snapshot().Format); Assert.False(state.IsDirty);
    }

    [Fact]
    public void InvalidImportAndCropDoNotLeavePartialChanges()
    {
        var page = Page(); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        Assert.Throws<ArgumentException>(() => state.Insert([Page(), page]));
        Assert.Throws<ArgumentException>(() => state.Crop(page.Id, new(599, 0, 2, 100)));
        Assert.Throws<ArgumentException>(() => state.Crop(page.Id, new(1.5, 0, 20, 100)));
        Assert.Throws<ArgumentException>(() => state.Crop(page.Id, new(0, 0, double.NaN, 100)));
        Assert.Equal(0, state.Revision); Assert.Equal(page, Assert.Single(state.Snapshot().Pages));
    }

    [Fact]
    public void FractionalPdfCropPreservesNativePrecisionAndUncropKeepsOtherEdits()
    {
        var page = Page(pdf: true); var state = new DocumentEditingState([page], EditingOutputFormat.Pdf);
        var crop = new EditingRectangle(1.25, 2.5, 200.75, 300.25);
        state.Crop(page.Id, crop); state.Rotate([page.Id], 1); state.SetColor([page.Id], EditingColorMode.Grayscale);
        Assert.Equal(crop, state.Snapshot().Pages[0].Crop); state.Uncrop([page.Id]);
        var result = state.Snapshot().Pages[0]; Assert.Equal(page.Crop, result.Crop); Assert.Equal(1, result.Transform.QuarterTurns); Assert.Equal(EditingColorMode.Grayscale, result.Color);
    }

    [Fact]
    public void AnnotationHydrationDoesNotDirtyButAuthoringSharesPageUndo()
    {
        var page = Page(); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        var opaque = new EditingAnnotation(Guid.NewGuid(), 0, EditingAnnotationKind.Opaque);
        Assert.True(state.LoadAnnotations(page.Id, new([opaque], true))); Assert.False(state.IsDirty); Assert.False(state.Snapshot().CanUndo);
        var note = new EditingAnnotation(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(10, 20, 80, 60), "synthetic-author",
            Style: new(0xff000000, 0xffffff00, 2, new("Arial", 12)), Text: "test note", CanEdit: true);
        state.AddAnnotation(page.Id, note); state.Rotate([page.Id], 1);
        Assert.Equal(2, state.Snapshot().Annotations![page.Id].Marks.Length);
        state.Undo(); Assert.Equal(0, state.Snapshot().Pages[0].Transform.QuarterTurns); Assert.True(state.IsDirty);
        state.Undo(); Assert.Equal(opaque, Assert.Single(state.Snapshot().Annotations![page.Id].Marks)); Assert.False(state.IsDirty);
        state.Redo(); var authored = state.Snapshot().Annotations![page.Id].Marks[1];
        Assert.Equal(note.Id, authored.Id); Assert.NotNull(authored.IndexLabel);
        Assert.False(state.LoadAnnotations(page.Id, new([]))); Assert.Equal(2, state.Snapshot().Annotations![page.Id].Marks.Length);
    }

    [Fact]
    public void AnnotationEditRestoresFullStyleAndCannotImpersonateSourceIdentity()
    {
        var page = Page(); var state = new DocumentEditingState([page], EditingOutputFormat.Pdf);
        var note = new EditingAnnotation(Guid.NewGuid(), 0, EditingAnnotationKind.Note, new(1, 2, 80, 50), "synthetic", "7",
            new(0xff000000, 0xffffff00, 1, new("Arial", 12)), "original", true);
        state.LoadAnnotations(page.Id, new([note]));
        Assert.Throws<ArgumentException>(() => state.EditAnnotation(page.Id, note with { SourceOrdinal = 1 }));
        Assert.False(state.IsDirty);
        var changed = note with { Text = "modified", Style = note.Style! with { LineWidth = 7, PrimaryColor = 0xff123456 } };
        state.EditAnnotation(page.Id, changed); state.Undo(); Assert.Equal(note, state.Snapshot().Annotations![page.Id].Marks[0]);
        state.Redo(); Assert.Equal(changed, state.Snapshot().Annotations![page.Id].Marks[0]);
    }

    [Fact]
    public void GroupFiltersStayOrdinalEvenWithCaseInsensitiveExternalSet()
    {
        var first = new EditingAnnotation(Guid.NewGuid(), 0, EditingAnnotationKind.Opaque, Group: "Exact");
        var second = first with { Id = Guid.NewGuid(), Group = "exact" };
        var filter = new EditingAnnotationView(EditingAnnotationViewMode.SelectedGroups, Groups: ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "Exact"));
        filter.Validate(); Assert.True(filter.Includes(first)); Assert.False(filter.Includes(second)); Assert.False(filter.Includes(first with { IsRemoved = true }));
    }

    [Fact]
    public void CoordinateMappingsRoundTripFractionalPointsAndExchangeIndependentDpiAxes()
    {
        var geometry = new EditingPageGeometry(600, 800, 200, 300, EditingCoordinateSpace.Pixels);
        var crop = new EditingRectangle(10, 20, 120, 200);
        for (int turn = 0; turn < 4; turn++) foreach (bool x in new[] { false, true }) foreach (bool y in new[] { false, true })
        {
            var transform = new EditingPageTransform(turn, x, y); var point = new EditingPoint(30.25, 47.75);
            Assert.Equal(point, transform.ToSource(transform.ToDisplay(point, crop), crop));
            var result = transform.OutputGeometry(geometry, crop);
            Assert.Equal(turn % 2 == 0 ? 200 : 300, result.DpiX); Assert.Equal(turn % 2 == 0 ? 300 : 200, result.DpiY);
            Assert.Equal(turn % 2 == 0 ? 120 : 200, result.Width);
        }
    }
}
