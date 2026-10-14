namespace DocView.Application;

/// <summary>Legacy-sized base thumbnails; the pixel budget retains a complete 1000-page document.</summary>
public static class ThumbnailProfile
{
    public const int Width = 110;
    public const int Height = 110;
    public const long CacheBytes = 64L * 1024 * 1024;
    public const int CacheEntries = 1024;
}