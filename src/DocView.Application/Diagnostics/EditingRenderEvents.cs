using Microsoft.Extensions.Logging;

namespace DocView.Application.Diagnostics;

/// <summary>Safe typed diagnostics for draft rendition reuse; never includes source paths, view groups or annotation content.</summary>
public static partial class EditingRenderEvents
{
    /// <summary>Session render workflow records only reviewed fixed outcome/purpose codes and bounded pixel-cache facts.</summary>
    [LoggerMessage(2210, LogLevel.Debug, "Editing rendition cache {CacheOutcome}, {Kind}, {Width}x{Height}; {CacheEntries} entries/{CacheBytes} bytes")]
    public static partial void Cache(ILogger logger, string cacheOutcome, string kind, int width, int height, int cacheEntries, long cacheBytes);
}
