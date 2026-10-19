namespace DocView.Imaging.Contracts;

/// <summary>Исходные размеры и ориентация одного растра без буфера пикселей, предположений о плотности и системных дескрипторов.</summary>
public sealed record RasterEncodedPage(int Width, int Height, int Orientation)
{
    /// <summary>Допуск памяти источника, независимый от меньшего предела пикселей видимой области.</summary>
    public const int MaximumPixels = 32_000_000;
    /// <summary>Отклоняет неподдерживаемое выделение памяти источника до запроса декодированных пикселей кодеку.</summary>
    public void Validate()
    {
        if (Width is < 1 or > 200000 || Height is < 1 or > 200000 || (long)Width * Height > MaximumPixels || Orientation is < 1 or > 8)
            throw new NotSupportedException("Raster source exceeds supported geometry.");
    }
}

/// <summary>Переносимый кодек локального растра только рабочего процесса, изолированный от интерфейса и решений о точности вывода.</summary>
/// <remarks>Single synchronous call at a time in the parent's finite job/process deadline. Caller retains an
/// immutable read lease; backend owns and closes its streams/codecs/pins. Inspect never decodes pixels. Render
/// transfers one opaque bounded BGRA display buffer, retaining no cache. No method modifies the input file.</remarks>
public interface IRasterPageDecoder
{
    /// <summary>Проверяет фактический кодек и однокадровые метаданные; неподдерживаемая анимация и несколько кадров явно отклоняются.</summary>
    RasterEncodedPage Inspect(string filePath, string expectedFormat);
    /// <summary>Декодирует и уменьшает зафиксированные обрезку и ориентацию источника в видимую область sRGB на белом фоне.</summary>
    PageFrame Render(PageRequest request);
}
