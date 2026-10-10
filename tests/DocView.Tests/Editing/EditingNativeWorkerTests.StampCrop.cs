using System.Buffers.Binary;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public async Task AdministrativePdfCropBmpUsesOriginalGridAfterNativeRoiRotationAndRetiresTemporaryLease(int rotation, bool flip)
    {
        string path = Path.Combine(directory, "stamp-source.pdf"); FixtureCorpus.WritePdf(path);
        byte[] original = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source) with { Crop = new(4, 5, 10, 20), Transform = new(rotation, flip, false), AnnotationOutput = EditingAnnotationOutput.Burn };
        var expected = EditingOutputGeometryPolicy.For(page, EditingOutputFormat.Tiff);
        var recipe = new DocumentEditingState([page], EditingOutputFormat.Tiff).Snapshot();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await using var output = await provider.PrepareNativeOutputAsync(recipe, [source], deadline.Token);
        Assert.Equal(expected, Assert.Single(output.NativePages));
        var frame = await provider.RenderAsync(output, Page(output), null, new(), (int)expected.Width, (int)expected.Height, deadline.Token);
        Assert.Equal((int)expected.Width, frame.Width); Assert.Equal((int)expected.Height, frame.Height);
        var bmp = await provider.EncodeStampBmpAsync(frame, expected.DpiX!.Value, expected.DpiY!.Value, deadline.Token);
        Assert.Equal(frame.Width, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(18)));
        Assert.Equal(frame.Height, BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(22)));
        Assert.Equal((int)Math.Round((float)expected.DpiX.Value / .0254), BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(38)));
        for (int y = 0; y < frame.Height; y++)
            Assert.Equal(frame.Pixels.AsSpan(y * frame.Width * 4, frame.Width * 4).ToArray(), bmp.AsSpan(54 + (frame.Height - y - 1) * frame.Width * 4, frame.Width * 4).ToArray());
        await output.DisposeAsync();
        Assert.Equal(original, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        var reread = await provider.RenderAsync(source, Page(source), null, new(), 32, 32, deadline.Token); Assert.True(reread.Width > 0);
    }
}
