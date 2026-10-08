using PdfSharp.Pdf.IO;

namespace DocView.Tests;

/// <summary>Independent read-back of a supervised native editor Download; paths are explicit private test inputs.</summary>
public sealed class EditorDownloadStandEvidenceTests
{
    [EditorDownloadEvidenceFact]
    public void SelectedRotatedPageAndPhysicalAuditMarkAreInActualPublishedPdf()
    {
        using var source = PdfReader.Open(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_SOURCE")!, PdfDocumentOpenMode.Import);
        using var output = PdfReader.Open(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_OUTPUT")!, PdfDocumentOpenMode.Import);
        Assert.True(source.PageCount > 1);
        Assert.Equal(1, output.PageCount);
        var original = source.Pages[0]; var actual = output.Pages[0];
        // The fixture starts unrotated. Native preparation may encode the quarter turn in
        // the page rotation or bake it into the page box; compare visible point dimensions.
        var width = actual.Rotate % 180 == 0 ? actual.Width.Point : actual.Height.Point;
        var height = actual.Rotate % 180 == 0 ? actual.Height.Point : actual.Width.Point;
        Assert.Equal(original.Height.Point, width, 2);
        Assert.Equal(original.Width.Point, height, 2);
        Assert.False(string.IsNullOrWhiteSpace(output.Info.Keywords));
    }

    public sealed class EditorDownloadEvidenceFactAttribute : FactAttribute
    {
        public EditorDownloadEvidenceFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_SOURCE")) ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_OUTPUT")))
                Skip = "Requires explicit supervised native editor output and source evidence paths.";
        }
    }
}
