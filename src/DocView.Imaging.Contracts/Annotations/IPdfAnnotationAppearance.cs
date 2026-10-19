namespace DocView.Imaging.Contracts;

/// <summary>Builds a single local vector appearance for the worker's native PDF annotation writer.</summary>
/// <remarks>Input uses PDF points and is borrowed private document content. The returned single-page PDF
/// byte array transfers to the caller, who may import it as a native XObject and release it immediately.
/// No full source page, filesystem, UI or permission is involved. Calls run sequentially inside the owned
/// memory/deadline-limited worker; cancellation is cooperative between native operations. A failure returns
/// no partial appearance. The native writer separately owns coordinate mapping, metadata and AP attachment.</remarks>
public interface IPdfAnnotationAppearance
{
    /// <summary>Maximum encoded bytes in one local appearance, checked before copying native output into managed memory.</summary>
    const int MaximumBytes = 16 * 1024 * 1024;

    /// <summary>Cumulative encoded appearance budget per preview/output request, enforced by the importing writer.</summary>
    const int MaximumRequestBytes = 64 * 1024 * 1024;

    /// <summary>Returns an owned local PDF of Bounds.Width by Bounds.Height; page placement is intentionally excluded.</summary>
    byte[] Create(NativeAnnotationEdit edit, CancellationToken token);
}
