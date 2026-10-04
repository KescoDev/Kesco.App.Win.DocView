using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task OpaqueTiffAnnotationPassesThroughExactlyButCannotBeSilentlyRotated()
    {
        string path = Path.Combine(directory, "opaque.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        byte[] opaque = [1, 2, 3, 4];
        using (var tiff = Tiff.Open(path, "r+"))
        {
            tiff.MergeFieldInfo([new TiffFieldInfo((TiffTag)32932, -3, -3, TiffType.BYTE, FieldBit.Custom, true, true, "OIAN_MARK_ATTRIBUTES")], 1);
            Assert.True(tiff.SetField((TiffTag)32932, opaque.Length, opaque)); Assert.True(tiff.RewriteDirectory());
        }
        byte[] originalHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        var existing = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        using (var reopened = Tiff.Open(PreparedPath(output, existing), "r"))
        {
            var tag = reopened.GetField((TiffTag)32932); Assert.NotNull(tag);
            Assert.Equal(opaque.Length, tag[0].ToInt()); Assert.Equal(opaque, tag[1].ToByteArray());
        }
        int files = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length;
        state.Rotate([page.Id], 1);
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default));
        Assert.True(state.IsDirty); Assert.Equal(1, state.Snapshot().Pages[0].Transform.QuarterTurns);
        Assert.Equal(files, Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length);
        Assert.Equal(originalHash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    [Fact]
    public async Task UnrepresentableWangTextRefusesOutputInsteadOfReplacingCharacters()
    {
        string path = Path.Combine(directory, "codepage.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        byte[] originalHash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], EditingOutputFormat.Tiff);
        state.LoadAnnotations(page.Id, await provider.ReadAnnotationsAsync(source, page, default));
        state.AddAnnotation(page.Id, new(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(4, 8, 40, 32), "synthetic-author", "1",
            new(0xff000000, 0xffffff00, 1, new("Arial", 6)), "漢字", true));
        int files = Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length;
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default));
        Assert.True(state.IsDirty); Assert.Equal(files, Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Length);
        Assert.Equal(originalHash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }
}
