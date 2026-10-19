using Microsoft.Extensions.Logging;

namespace DocView.Application.Diagnostics;

/// <summary>Безопасная типизированная диагностика повторного использования черновых представлений; не содержит путей источников, групп отображения и содержимого аннотаций.</summary>
public static partial class EditingRenderEvents
{
    /// <summary>Отрисовка сеанса записывает только проверенные постоянные коды результата и назначения и ограниченные сведения о кэше пикселей.</summary>
    [LoggerMessage(2210, LogLevel.Debug, "Editing rendition cache {CacheOutcome}, {Kind}, {Width}x{Height}; {CacheEntries} entries/{CacheBytes} bytes")]
    public static partial void Cache(ILogger logger, string cacheOutcome, string kind, int width, int height, int cacheEntries, long cacheBytes);
}
