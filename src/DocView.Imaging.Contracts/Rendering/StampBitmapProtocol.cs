namespace DocView.Imaging.Contracts;

/// <summary>Один закрытый запрос декодирования выбранного штампа; закодированные байты следуют после ограниченного заголовка как двоичные данные.</summary>
/// <remarks>InternalMark selects the verified DSP white key; ordinary stamps use bottom-left RGB. This technical
/// switch grants no signature/DB authority. The parent closes stdin after exactly EncodedBytes.</remarks>
public sealed record StampBitmapRequest(int Version, int EncodedBytes, bool InternalMark);
/// <summary>Ограниченный закрытый ответ с последующими BGRA-пикселями с непреумноженной прозрачностью; ошибочные ответы не содержат пикселей и диагностического содержимого.</summary>
public sealed record StampBitmapReply(int Version, int Width, int Height, double DpiX, double DpiY, int ByteCount,
    long DecodeMilliseconds, string? Error = null);
/// <summary>Одно представление штампа с фактической физической плотностью во владении вызывающей стороны, без пути и дескрипторов интерфейса и системы.</summary>
/// <remarks>Worker mutates private pixels during decode only. After transfer callers borrow immutable pixels;
/// placement and compositor own their display references and release them on replacement/close.</remarks>
public sealed record StampBitmap(AnnotationRasterImage Image, double DpiX, double DpiY);

/// <summary>Версионированные ограничения памяти и стандартных потоков выбранного штампа, общие для приложения, родительского транспорта и изолированного процесса.</summary>
public static class StampBitmapProtocol
{
    /// <summary>Версия однократной передачи; старые режимы не трактуют этот ввод как страницу документа скрыто.</summary>
    public const int Version = 1;
    /// <summary>Небольшой пакет метаданных JSON; содержимое битмапа не становится base64 и журналируемым JSON.</summary>
    public const int MaximumHeaderBytes = 4096;
    /// <summary>Предел закодированного источника до выделения памяти и чтения с обеих сторон.</summary>
    public const int MaximumEncodedBytes = 8 * 1024 * 1024;
    /// <summary>Отклоняет неверные версии и чрезмерные данные до чтения закрытых байтов битмапа.</summary>
    public static void Validate(StampBitmapRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version != Version || request.EncodedBytes is < 1 or > MaximumEncodedBytes)
            throw new ArgumentException("Invalid stamp decode request.");
    }
}
