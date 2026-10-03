namespace DocView.Imaging.Contracts;

/// <summary>Explicit private-worker colour intent, independent of annotation appearance and viewer visibility.</summary>
/// <remarks>Preserve/Color retain source colours and precision. Grayscale/BlackWhite request an explicit
/// conversion; unsupported colour management, transparency or document formats must fail before publication.</remarks>
public enum NativePixelColor
{
    /// <summary>Retain inspected source representation.</summary>
    Preserve,
    /// <summary>Restore original source colours; does not invent colour information for a monochrome original.</summary>
    Color,
    /// <summary>Convert source samples to unsigned 8-bit luminance using the shared integer formula.</summary>
    Grayscale,
    /// <summary>Convert shared luminance to one bit with white at 128 and above; no hidden dithering.</summary>
    BlackWhite
}
