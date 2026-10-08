using System.Security.Cryptography;
using DocView.Application;
using DocView.ImagingFixtures;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task HeldImportUsesExactNativeHandleAfterNameReplacementAndLeavesCallerOwnership(bool pdf, bool asynchronous)
    {
        string path = Path.Combine(directory, pdf ? "held.pdf" : "held.tif");
        if (pdf) FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 64, 96, 2);
        byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            4096, asynchronous ? FileOptions.Asynchronous : FileOptions.None);
        await using var provider = Provider(); using var choice = provider.RegisterHeldImport(input, pdf ? "PDF" : "TIF");
        string moved = path + ".original";
        File.Move(path, moved); await File.WriteAllBytesAsync(path, [1, 2, 3]);
        input.Position = 7;
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        Assert.Equal(pdf ? 3 : 2, source.NativePages.Length);
        var frame = await provider.RenderAsync(source, Page(source), null, new(), 64, 64, default);
        Assert.NotEmpty(frame.Pixels);
        await Assert.ThrowsAnyAsync<Exception>(() => provider.OpenImportAsync(choice.Selection, default));
        await source.DisposeAsync(); await provider.DisposeAsync();
        Assert.True(input.CanRead);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(moved)));
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(path));
        Assert.Empty(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task HeldImportRefusesMalformedContentAndDisposedRegistrationsWithoutClosingCaller()
    {
        string path = Path.Combine(directory, "broken.tif"); await File.WriteAllBytesAsync(path, [1, 2, 3]);
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        await using var provider = Provider();
        var abandoned = provider.RegisterHeldImport(input, "TIF"); abandoned.Dispose();
        await Assert.ThrowsAnyAsync<Exception>(() => provider.OpenImportAsync(abandoned.Selection, default));
        using var chosen = provider.RegisterHeldImport(input, "TIF");
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.OpenImportAsync(chosen.Selection, default));
        Assert.True(input.CanRead);
        await provider.DisposeAsync();
        Assert.True(input.CanRead);
    }
}
