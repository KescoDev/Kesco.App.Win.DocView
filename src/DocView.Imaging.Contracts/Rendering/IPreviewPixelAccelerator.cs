namespace DocView.Imaging.Contracts;

/// <summary>Необязательное ускорение точных перестановок пикселей отображения только в рабочем процессе, независимо от интерфейса и кодеков.</summary>
/// <remarks>Caller lends immutable opaque BGRA pixels. A successful call transfers a new bounded buffer;
/// false leaves the source untouched and requires the caller's CPU path. Calls are serial on the owning
/// worker thread; its process deadline bounds driver calls. No file, persistence or cache side effects.</remarks>
public interface IPreviewPixelAccelerator
{
    /// <summary>Пытается применить исходную ориентацию 1–8, отражения исходных осей, затем четверти оборота по часовой стрелке.</summary>
    bool TryTransform(byte[] source, int width, int height, int orientation, int quarterTurns,
        bool flipX, bool flipY, out byte[]? output);
}
