namespace DocView.Imaging.Contracts;

/// <summary>Optional worker-only acceleration of exact display pixel permutations, independent of UI and codecs.</summary>
/// <remarks>Caller lends immutable opaque BGRA pixels. A successful call transfers a new bounded buffer;
/// false leaves the source untouched and requires the caller's CPU path. Calls are serial on the owning
/// worker thread; its process deadline bounds driver calls. No file, persistence or cache side effects.</remarks>
public interface IPreviewPixelAccelerator
{
    /// <summary>Attempts source orientation (1–8), original-axis flips, then clockwise quarter turns.</summary>
    bool TryTransform(byte[] source, int width, int height, int orientation, int quarterTurns,
        bool flipX, bool flipY, out byte[]? output);
}
