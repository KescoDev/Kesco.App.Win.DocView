namespace DocView.Imaging.Contracts;

/// <summary>Непрозрачный декодер отсчётов только рабочего процесса для допустимого преобразования растров средствами формата, отдельный от отображения.</summary>
/// <remarks>The native writer owns a sealed seekable stream and one bounded shared BGRA8 scratch buffer.
/// Adapter borrows them for one synchronous call, owns/disposes its codec/stream wrappers/pins, and never
/// resamples, applies EXIF rotation, premultiplies or substitutes a display frame. Container/color/profile
/// admission belongs to Imaging before Decode. Parent job/deadline bounds non-cooperative native work;
/// caller observes errors and discards partial pixels. Calls must not overlap on the borrowed stream/buffer.</remarks>
public interface INativeRasterPixelDecoder
{
    /// <summary>Проверяет истинную геометрию и ориентацию однокадрового источника без выделения полной декодированной страницы; поток принадлежит вызывающей стороне.</summary>
    RasterEncodedPage Inspect(Stream source, string expectedFormat);
    /// <summary>Заполняет ровно width×height×4 заимствованных байтов BGRA8 в исходном размере; ошибка не передаёт допустимый частичный результат.</summary>
    void Decode(Stream source, string expectedFormat, RasterEncodedPage expected, Memory<byte> target, CancellationToken token);
}

/// <summary>Общий допуск закодированного источника для декодирования отсчётов формата; защищает адаптеры и вызывающие стороны до выделения памяти кодеком.</summary>
public static class NativeRasterDecodeLimits
{
    /// <summary>Существующая поддержка обычного и прогрессивного JPEG, независимая от большего предела источника TIFF.</summary>
    public const long MaximumJpegBytes = 16 * 1024 * 1024;
    /// <summary>Поддержка статического PNG8 в пределах памяти и срока рабочего процесса, включая возможные снимки закодированного потока.</summary>
    public const long MaximumPngBytes = 64 * 1024 * 1024;
    /// <summary>Допускает только реализованные форматы; более широкие возможности декодера и метаданных не угадываются.</summary>
    public static long MaximumEncodedBytes(string format) => format switch
    { "JPG" => MaximumJpegBytes, "PNG" => MaximumPngBytes, _ => throw new NotSupportedException("Unsupported native raster encoding.") };
}
