namespace DocView.Application;

/// <summary>Границы видимой области в пикселях устройства для запроса параметров экрана без дескриптора окна и зависимости от интерфейса.</summary>
public readonly record struct PhysicalDisplayRegion(int Left, int Top, int Width, int Height)
{
    /// <summary>Отклоняет пустую геометрию и переполнение до передачи прямоугольника платформенному API.</summary>
    public void Validate()
    {
        if (Width <= 0 || Height <= 0 || (long)Left + Width > int.MaxValue || (long)Top + Height > int.MaxValue)
            throw new ArgumentException("Invalid display region.");
    }
}

/// <summary>Физическая плотность, заявленная производителем, вдоль текущих осей рабочего стола; логическое DPI интерфейса измеряется отдельно.</summary>
/// <remarks>Does not certify a manually calibrated display. Unknown metadata is represented by a null result, never by 96 DPI.</remarks>
public readonly record struct PhysicalDisplayDensity(double PixelsPerInchX, double PixelsPerInchY)
{
    /// <summary>Отклоняет неизвестные значения, представленные нулём, и неконечные измерения до передачи модели представления.</summary>
    public void Validate()
    {
        if (!double.IsFinite(PixelsPerInchX) || !double.IsFinite(PixelsPerInchY) || PixelsPerInchX <= 0 || PixelsPerInchY <= 0)
            throw new ArgumentException("Invalid physical display density.");
    }
}

/// <summary>Платформенный интерфейс необязательных физических сведений для области, целиком находящейся на одном однозначно определённом экране.</summary>
/// <remarks>The editor View owns and observes each call through one bounded queue. Implementations must avoid UI-thread
/// I/O, discard ambiguous or stale topology, and document cancellation limits of synchronous OS APIs. No document data is read.</remarks>
public interface IPhysicalDisplayReader
{
    /// <summary>Читает текущие параметры экрана либо возвращает null, если платформа не подтверждает физическую плотность.</summary>
    /// <param name="region">Measured viewport in desktop device pixels, not logical layout units.</param>
    /// <param name="cancellationToken">Owner cancellation/deadline, observed between platform calls.</param>
    /// <returns>Optional density; the caller owns the returned Task and rejects obsolete viewport results.</returns>
    Task<PhysicalDisplayDensity?> ReadAsync(PhysicalDisplayRegion region, CancellationToken cancellationToken);
}
