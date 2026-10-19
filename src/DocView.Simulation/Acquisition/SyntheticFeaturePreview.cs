using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Simulation;

/// <summary>Synthetic display rendition for feature-flow verification; no document/native fidelity claim.</summary>
public sealed class SyntheticFeaturePreview : IIncomingPreviewRenderer
{
    /// <inheritdoc />
    public ValueTask<PageFrame> RenderAsync(IIncomingFileRead source, int pageIndex, CancellationToken token)
    { token.ThrowIfCancellationRequested(); if (pageIndex != 0) throw new ArgumentOutOfRangeException(nameof(pageIndex)); return ValueTask.FromResult(Create()); }
    /// <summary>Builds one bounded BGRA test page with a coloured check band; no TIFF/PDF is decoded.</summary>
    public static PageFrame Create()
    {
        const int width = 240, height = 320;
        byte[] pixels = new byte[width * height * 4];
        for (int index = 0; index < pixels.Length; index += 4)
        {
            int y = index / 4 / width;
            pixels[index] = y is > 50 and < 80 ? (byte)220 : (byte)255;
            pixels[index + 1] = y is > 50 and < 80 ? (byte)160 : (byte)255;
            pixels[index + 2] = y is > 50 and < 80 ? (byte)60 : (byte)255;
            pixels[index + 3] = 255;
        }
        return new(1, width, height, pixels, 0);
    }
}
