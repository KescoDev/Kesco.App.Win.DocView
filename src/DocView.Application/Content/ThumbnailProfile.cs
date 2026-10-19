namespace DocView.Application;

/// <summary>Базовые миниатюры прежнего размера; лимит пикселей вмещает весь документ на 1000 страниц.</summary>
public static class ThumbnailProfile
{
    public const int Width = 110;
    public const int Height = 110;
    public const long CacheBytes = 64L * 1024 * 1024;
    public const int CacheEntries = 1024;
}