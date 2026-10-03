namespace DocView.Imaging.Contracts;

/// <summary>Worker-local native pixel decoding after managed PNG container and geometry admission.</summary>
/// <remarks>Used by the stamp decoder. Borrows immutable encoded memory until return and transfers one
/// top-down straight-alpha BGRA array to the caller. No density inference, color-key policy, filesystem,
/// UI or DB access. The parent process owns the native-call deadline; cancellation is checked around it.</remarks>
public interface IPngRasterDecoder
{
    /// <summary>Decodes a complete static PNG into the exact previously validated dimensions; partial output is an error.</summary>
    AnnotationRasterImage Decode(ReadOnlyMemory<byte> encoded, int width, int height, CancellationToken token);
}
