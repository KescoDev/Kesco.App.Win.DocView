using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class LegacyListMenu60Tests
{
    private static string[] Keys(LegacyListMenuContext60 context) => LegacyListMenu60.Describe(context).Where(x => x.Key is not null).Select(x => x.Key!).ToArray();
    [Fact]
    public void ArchiveSingleHasSourceOrderAndAllLegacyCommands() => Assert.Equal(new[] {
        "ScannerAdd", "AddImage", "ChildForm", "SavePart", "SaveSelected", "AddForm", "SendMessage", "AnswerForm", "MarkRead",
        "WorkPlaces", "EndWork", "PersonFolder", "OpenWindow", "DeleteDocument", "CopyId", "CopyName", "CopyLink", "Refresh", "Properties"
    }, Keys(new(LegacyListMenuKind60.Archive, 1, InWork: true, ReadMarks: true)));
    [Fact]
    public void ArchiveMultipleNeverAcquiresSingleDocumentMutations() => Assert.Equal(new[] { "MarkRead", "SendMessage", "WorkPlaces", "EndWork", "OpenWindow" }, Keys(new(LegacyListMenuKind60.Archive, 3, true, true)));
    [Fact]
    public void NonWorkSelectionOffersPlacementInsteadOfEndingObservedWork() => Assert.Equal(new[] { "SendMessage", "AddToWork", "OpenWindow" }, Keys(new(LegacyListMenuKind60.Archive, 2)));
    [Fact]
    public void ZeroSelectionIsSourceSpecific()
    {
        Assert.Empty(Keys(new(LegacyListMenuKind60.Archive, 0)));
        Assert.Empty(Keys(new(LegacyListMenuKind60.DiskImages, 0)));
        Assert.Equal(new[] { "Refresh" }, Keys(new(LegacyListMenuKind60.Scanner, 0)));
        Assert.Empty(Keys(new(LegacyListMenuKind60.OuterScanner, 0)));
    }
    [Fact]
    public void ScannerAndDiskRowsKeepDifferentLegacyOrdering()
    {
        Assert.Equal(new[] { "Save", "SavePart", "SaveSelected", "OpenWindow", "Refresh", "Properties" }, Keys(new(LegacyListMenuKind60.Scanner, 1)));
        Assert.Equal(new[] { "Save", "SavePart", "SaveSelected", "OpenWindow", "Properties", "Refresh" }, Keys(new(LegacyListMenuKind60.DiskImages, 1)));
        Assert.Equal(new[] { "Properties" }, Keys(new(LegacyListMenuKind60.OuterScanner, 1)));
        Assert.Equal(new[] { "OpenWindow" }, Keys(new(LegacyListMenuKind60.Scanner, 3)));
    }
}
