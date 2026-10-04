using System.Security.Cryptography;
using DocView.Domain;
using DocView.ImagingFixtures;
using UglyToad.PdfPig;

namespace DocView.Tests;

/// <summary>Independent PdfPig structure/text reader for tiny trusted native-output fixtures; no production dependency.</summary>
public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task IndependentPdfReaderConfirmsOrderCropRotationAndPreservedTextVectorFontResources()
    {
        string path = Path.Combine(directory, "independent-source.pdf"); FixtureCorpus.WritePdf(path);
        byte[] originalHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        using var reference = PdfDocument.Open(path);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var first = Page(source); var second = Page(source, 1); var third = Page(source, 2);
        var state = new DocumentEditingState([first, second, third], EditingOutputFormat.Pdf);
        state.Shift(third.Id, -1); state.Shift(third.Id, -1); state.Delete([second.Id]);
        state.Crop(third.Id, new(10, 20, 580, 760)); state.Rotate([third.Id], 1);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        Assert.InRange(output.Bytes, 1, 2 * 1024 * 1024);
        using var actual = PdfDocument.Open(PreparedPath(output)); Assert.Equal(2, actual.NumberOfPages);
        var rotated = actual.GetPage(1); Assert.Equal(760, rotated.Width, 4); Assert.Equal(580, rotated.Height, 4);
        foreach (var (sourceIndex, targetIndex) in new[] { (3, 1), (1, 2) })
        {
            var before = reference.GetPage(sourceIndex); var after = actual.GetPage(targetIndex);
            // Fixture content order checks preserved glyphs, not natural reading order after rotation.
            Assert.Equal(before.Text, after.Text); Assert.NotEmpty(after.Letters);
            Assert.Equal(before.Letters.Select(letter => letter.FontName).Distinct().Order(), after.Letters.Select(letter => letter.FontName).Distinct().Order());
            Assert.True(after.Paths.Count >= before.Paths.Count); Assert.Empty(after.GetImages());
        }
        Assert.Equal(600, actual.GetPage(2).Width, 4); Assert.Equal(800, actual.GetPage(2).Height, 4);
        Assert.Equal(originalHash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    [Fact]
    public async Task IndependentPdfReaderSeesUnicodeNoteAndSeparateNormalAppearanceWithoutRasterizingBase()
    {
        string path = Path.Combine(directory, "independent-note.pdf"); FixtureCorpus.WritePdf(path);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Pdf);
        state.LoadAnnotations(page.Id, await provider.ReadAnnotationsAsync(source, page, default));
        const string text = "Заметка PDF — проверка\nUnicode: Ω\tאבג 123 مرحبا";
        state.AddAnnotation(page.Id, new(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(40, 100, 300, 80), "synthetic-author", "1",
            new(0xff000000, 0xffffff00, 1, new("Arial", 12)), text, true));
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        Assert.InRange(output.Bytes, 1, 2 * 1024 * 1024);
        using var actual = PdfDocument.Open(PreparedPath(output)); var reopened = actual.GetPage(1);
        var annotation = Assert.Single(reopened.GetAnnotations()); Assert.Equal(text, annotation.Content);
        Assert.True(annotation.HasNormalAppearance); Assert.NotNull(annotation.NormalAppearance);
        Assert.Equal(300, annotation.Rectangle.Width, 4); Assert.Equal(80, annotation.Rectangle.Height, 4);
        Assert.Contains("DocView - synthetic archive", reopened.Text); Assert.NotEmpty(reopened.Paths); Assert.Empty(reopened.GetImages());
    }
}
