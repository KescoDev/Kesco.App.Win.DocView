using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Собственный защищённый растровый источник, последовательно заимствуемый плитками TIFF и встраиванием исходных строк PDF.</summary>
/// <remarks>BMP reads bounded file windows; JPEG/PNG borrow one writer-scoped decode scratch. No authority,
/// display frame or cache enters this contract. Writer releases page pixels in finally and disposes all
/// source guards only after closed-output verification. The PDF writer borrows normalized rows through
/// the source's IRasterMonochromeSource contract; it does not use preview samples. Streams/buffers cannot be used concurrently.</remarks>
internal interface IRasterTiffOutputSource : IDisposable
{
    /// <summary>Признак общего контракта монохромного просмотра и вывода источника; false запрещает преобразование только вывода.</summary>
    bool SupportsMonochrome { get; }
    /// <summary>Перепроверяет зафиксированные исходные геометрию и плотность по защищённому источнику до создания результата.</summary>
    void Confirm(NativeEditingPage page);
    /// <summary>Заполняет заимствованное нормализованное окно BGR сверху вниз не более 256×256 отсчётов.</summary>
    void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token);
    /// <summary>Завершает заимствование пикселей страницы при успехе, ошибке и отмене; источник остаётся во владении до повторного открытия результата.</summary>
    void ReleasePixels();
}

/// <summary>Одна отложенно выделяемая память декодирования библиотеки на средство записи TIFF/PDF или просмотр, повторно используемая выбранными страницами JPEG/PNG.</summary>
internal sealed class RasterTiffDecodeBuffer : IDisposable
{
    private readonly int capacity;
    private byte[]? pixels;
    private bool disposed;

    /// <summary>Максимальное выделение памяти выбранных JPEG/PNG одного средства записи, определяемое только после проверки всех сведений плана.</summary>
    internal RasterTiffDecodeBuffer(NativeOutputPlan plan) : this(plan.Pages
        .Where(page => NativeSourceFormat.FromPath(plan.Sources[page.Source].FilePath) is "JPG" or "PNG")
        .Select(page => checked(page.Page.Raster!.RawWidth * page.Page.Raster.RawHeight * 4)).DefaultIfEmpty(0).Max())
    { }

    /// <summary>Точное выделение декодированной памяти одной отрисовки; нулевая ёмкость разрешена только записи без декодируемого растрового источника.</summary>
    internal RasterTiffDecodeBuffer(int capacity)
    {
        if (capacity < 0 || capacity > RasterEncodedPage.MaximumPixels * 4) throw new UnsupportedDocumentFeaturesException();
        this.capacity = capacity;
    }

    /// <summary>Предоставляет точную начальную область для декодирования библиотекой; вызывающая сторона завершает страницу до заимствования той же памяти другим источником.</summary>
    internal Memory<byte> Borrow(int bytes)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bytes < 1 || bytes > capacity || capacity > RasterEncodedPage.MaximumPixels * 4)
            throw new UnsupportedDocumentFeaturesException();
        pixels ??= new byte[capacity]; return pixels.AsMemory(0, bytes);
    }

    /// <summary>Очищает закрытые отсчёты при завершении записи, удаляет единственного владельца временной памяти и не попадает в кэш отображения и полных страниц.</summary>
    public void Dispose() { if (disposed) return; disposed = true; if (pixels is not null) Array.Clear(pixels); pixels = null; }
}

/// <summary>Выбирает точный адаптер источника после проверки плана без запасного формата и временного промежуточного преобразования.</summary>
internal static class RasterTiffOutputSource
{
    /// <summary>Передаёт защищённый адаптер после проверки; вызывающая сторона владеет источником и отдельной общей временной памятью.</summary>
    internal static IRasterTiffOutputSource Open(NativeOutputSource source, byte[] buffer, INativeRasterPixelDecoder? decoder,
        RasterTiffDecodeBuffer scratch, CancellationToken token) => NativeSourceFormat.FromPath(source.FilePath) switch
        {
            "BMP" => BmpNativeOutputSource.Open(source, buffer, token),
            "JPG" or "PNG" when decoder is not null => DecodedRasterNativeSource.Open(source, buffer, decoder, scratch, token),
            _ => throw new UnsupportedDocumentFeaturesException()
        };
}
