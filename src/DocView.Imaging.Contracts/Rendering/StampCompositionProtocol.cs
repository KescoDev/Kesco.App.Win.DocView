namespace DocView.Imaging.Contracts;

/// <summary>Закрытый однократный запрос наложения; за ограниченным заголовком следуют базовые пиксели и последовательные закодированные слои.</summary>
public sealed record StampCompositionRequest(int Version, int Width, int Height, int PageCount, int LayerCount,
    StampPageSpace Page, AnnotationRasterTransform PageToFrame);
/// <summary>Технические размещение, прозрачность и количество байтов одного слоя; закодированное содержимое передаётся отдельно двоичными данными.</summary>
public sealed record StampCompositionLayerHeader(StampPlacement Placement, bool InternalMark, int EncodedBytes);
/// <summary>Закрытый результат композиции; только успех содержит новый непрозрачный кадр BGRA без подтверждения кэша базового файла.</summary>
public sealed record StampCompositionReply(int Version, int Width, int Height, int PageCount, int ByteCount,
    long ElapsedMilliseconds, string? Error = null);
/// <summary>Один заимствованный источник асинхронного отправителя вызывающей стороны; освобождается при переходе перечисления дальше.</summary>
/// <remarks>Memory stays immutable through the next MoveNext/disposal. Producer performs any authorized DB read;
/// no DB references or authority enter the worker. InternalMark selects the fixed client-artwork transparency.</remarks>
public sealed record EncodedStampLayer(StampPlacement Placement, bool InternalMark, ReadOnlyMemory<byte> Encoded);

/// <summary>Общие строгие ограничения пакетов и памяти последовательной композиции штампов, отдельные от отрисовки файлов.</summary>
public static class StampCompositionProtocol
{
    /// <summary>Отдельные режим и версия не дают старому рабочему процессу принять байты наложения за простой запрос страницы.</summary>
    public const int Version = 1;
    /// <summary>Каждый пакет JSON мал; содержимое изображений передаётся двоично, а не JSON/base64.</summary>
    public const int MaximumHeaderBytes = 4096;
    /// <summary>Соответствует существующему пределу проверки подписей без допуска неограниченных циклов рабочего процесса.</summary>
    public const int MaximumLayers = 4096;
    /// <summary>Общий предел закодированной работы композиции, а не указание загрузить весь ввод в буфер.</summary>
    public const long MaximumEncodedBytes = 64L * 1024 * 1024;

    /// <summary>Отклоняет невозможную исходную геометрию и неограниченное выделение памяти до чтения базового кадра.</summary>
    public static void Validate(StampCompositionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version != Version || request.Width is < 1 or > PageProtocol.MaxDimension ||
            request.Height is < 1 or > PageProtocol.MaxDimension || (long)request.Width * request.Height > PageProtocol.MaxPixels ||
            request.PageCount < 1 || request.LayerCount is < 0 or > MaximumLayers ||
            request.Page is not { Width: > 0, Height: > 0 } page || !double.IsFinite(page.DpiX) || page.DpiX <= 0 ||
            !double.IsFinite(page.DpiY) || page.DpiY <= 0) throw new ArgumentException("Invalid stamp composition request.");
        request.PageToFrame.Validate();
    }
    /// <summary>Проверяет каждый заголовок до выделения и отправки закодированных байтов; фактические DPI и отсчёты проверяет декодер.</summary>
    public static void Validate(StampCompositionLayerHeader layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (layer.EncodedBytes is < 1 or > StampBitmapProtocol.MaximumEncodedBytes ||
            layer.Placement is null || layer.Placement.SavedPageRotation is not (0 or 90 or 180 or 270))
            throw new ArgumentException("Invalid stamp composition layer.");
    }
}
