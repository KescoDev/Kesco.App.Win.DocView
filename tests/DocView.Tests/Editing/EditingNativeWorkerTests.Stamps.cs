using System.Security.Cryptography;
using DocView.Application;
using DocView.Infrastructure;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task InternalMarkUsesOriginalDensityAndWhiteTransparencyThroughPrivateWorker()
    {
        var encoded = await new EmbeddedInternalMarkArtwork().ReadAsync(default);
        Assert.Equal("554FE001F3DC0945C5E5EFC53524257D2CD48246494D27B9E04883EA510CD171", Convert.ToHexString(SHA256.HashData(encoded.Span)));
        await using var provider = Provider(); var stamp = await provider.DecodeStampAsync(encoded, true, default);
        Assert.Equal(223, stamp.Image.Width); Assert.Equal(112, stamp.Image.Height);
        Assert.Equal(3780 * .0254, stamp.DpiX, 5); Assert.Equal(stamp.DpiX, stamp.DpiY);
        var alpha = stamp.Image.Pixels.Where((_, index) => index % 4 == 3).ToArray();
        Assert.Contains((byte)0, alpha); Assert.Contains((byte)255, alpha); Assert.All(alpha, value => Assert.True(value is 0 or 255));
        Assert.Equal("554FE001F3DC0945C5E5EFC53524257D2CD48246494D27B9E04883EA510CD171", Convert.ToHexString(SHA256.HashData(encoded.Span)));
    }

    [Fact]
    public async Task OrdinaryAndInternalMarksHaveDistinctTransparencyPolicies()
    {
        string path = Path.Combine(directory, "stamp.bmp"); WriteClientBmp(path); byte[] encoded = await File.ReadAllBytesAsync(path);
        await using var provider = Provider();
        var ordinary = await provider.DecodeStampAsync(encoded, false, default);
        var internalMark = await provider.DecodeStampAsync(encoded, true, default);
        Assert.Single(ordinary.Image.Pixels.Where((value, index) => index % 4 == 3 && value == 0));
        Assert.All(internalMark.Image.Pixels.Where((_, index) => index % 4 == 3), value => Assert.Equal(255, value));
        Assert.Equal(ordinary.Image.Width, internalMark.Image.Width); Assert.InRange(ordinary.DpiX, 299, 301);
    }

    [Fact]
    public async Task MalformedStampFailsSafelyAndDoesNotPoisonTheNextDecode()
    {
        await using var provider = Provider();
        await Assert.ThrowsAsync<DocumentContentException>(() => provider.DecodeStampAsync(new byte[] { 1, 2, 3 }, false, default));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var encoded = await new EmbeddedInternalMarkArtwork().ReadAsync(default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.DecodeStampAsync(encoded, true, cancellation.Token));
        Assert.Equal(223, (await provider.DecodeStampAsync(encoded, true, default)).Image.Width);
    }
}
