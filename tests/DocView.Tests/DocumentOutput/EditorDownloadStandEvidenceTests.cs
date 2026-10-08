using PdfSharp.Pdf.IO;
using BitMiracle.LibTiff.Classic;

namespace DocView.Tests;

/// <summary>Independent read-back of a supervised native editor Download; paths are explicit private test inputs.</summary>
public sealed class EditorDownloadStandEvidenceTests
{
    [EditorTiffDownloadEvidenceFact]
    public void SelectedRotatedPageAndPhysicalAuditMarkAreInActualPublishedTiff()
    {
        using var source = Tiff.Open(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_TIFF_SOURCE")!, "r");
        using var output = Tiff.Open(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_TIFF_OUTPUT")!, "r");
        Assert.NotNull(source); Assert.NotNull(output);
        Assert.True(source.NumberOfDirectories() >= 1); Assert.Equal(1, output.NumberOfDirectories());
        int originalWidth = source.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
        int originalHeight = source.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        int width = output.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
        int height = output.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        Assert.Equal(originalHeight, width); Assert.Equal(originalWidth, height);
        var mark = output.GetField(TiffTag.IMAGEDESCRIPTION)?[0].ToString();
        Assert.NotNull(mark);
        Assert.Matches("^00714D50-[0-9A-F]{4,}#D-[0-9A-F]{4,}-[0-9A-F]{4,}$", mark);
        int sourceImageId = int.Parse(Path.GetFileNameWithoutExtension(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_TIFF_SOURCE")!),
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(sourceImageId, Convert.ToInt32(mark.Split('-')[2], 16));
        var pixels = new int[checked(width * height)];
        Assert.True(output.ReadRGBAImageOriented(width, height, pixels, Orientation.TOPLEFT));
    }

    public sealed class EditorTiffDownloadEvidenceFactAttribute : FactAttribute
    {
        public EditorTiffDownloadEvidenceFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_TIFF_SOURCE")) ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCVIEW_TEST_EDITOR_TIFF_OUTPUT")))
                Skip = "Requires explicit supervised native TIFF editor output and source evidence paths.";
        }
    }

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
