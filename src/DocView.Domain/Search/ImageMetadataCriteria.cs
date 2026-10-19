namespace DocView.Domain;

/// <summary>Сохранённые измерения изображения для поиска без декодирования файла.</summary>
public enum ImageMeasurement
{
    /// <summary>Зарегистрированная длина сжатого файла в байтах, а не память распакованного растра.</summary>
    SizeBytes,
    /// <summary>Зарегистрированное число страниц файла изображения.</summary>
    Pages
}

/// <summary>Включительные границы сохранённого измерения; обратные границы намеренно не дают совпадений.</summary>
/// <remarks>All image ranges, formats and positive storage conditions in a query must hold for
/// one image. Null bounds are open-ended; both null is invalid. Legacy integer metadata is used
/// directly without rounding, unit guessing, reading files or changing the recorded measurements.</remarks>
public sealed class ImageRangeCriterion : DocumentCriterion
{
    /// <summary>Сравниваемое сохранённое измерение.</summary>
    public ImageMeasurement Measurement { get; }
    /// <summary>Включительная нижняя граница при наличии.</summary>
    public int? Minimum { get; }
    /// <summary>Включительная верхняя граница при наличии.</summary>
    public int? Maximum { get; }
    /// <summary>Фиксирует целочисленные границы независимо от БД и представления.</summary>
    public ImageRangeCriterion(ImageMeasurement measurement, int? minimum, int? maximum)
    {
        if (!Enum.IsDefined(measurement)) throw new ArgumentOutOfRangeException(nameof(measurement));
        if (minimum is null && maximum is null) throw new ArgumentException("An image range needs a bound.");
        Measurement = measurement; Minimum = minimum; Maximum = maximum;
    }
    /// <summary>Проверяет сохранённое значение; общий контракт включительных границ для имитатора и модульных тестов.</summary>
    public bool Matches(int value) => (!Minimum.HasValue || value >= Minimum) && (!Maximum.HasValue || value <= Maximum);
}

/// <summary>Поисковый выбор двух форматов, разрешённых для хранения в БД.</summary>
public enum StoredImageFormatSelection
{
    /// <summary>Любой допустимый формат; сохраняет прежнее отсутствие ограничения формата.</summary>
    Any,
    /// <summary>Формат TIFF, сохраняемый как TIF.</summary>
    Tiff,
    /// <summary>Формат PDF.</summary>
    Pdf
}

/// <summary>Требует изображение выбранного сохранённого формата на том же изображении, что остальные фильтры метаданных.</summary>
/// <remarks>DIV-023 clarification: only TIF/PDF are stored; other locally opened formats must be
/// converted before database persistence. Any is still image existence, not an unrestricted document search.</remarks>
public sealed class ImageFormatCriterion : DocumentCriterion
{
    /// <summary>Один формат либо оба допустимых сохранённых формата.</summary>
    public StoredImageFormatSelection Selection { get; }
    /// <summary>Отклоняет неизвестный типизированный выбор; разбор XML отдельно сохраняет исходное представление.</summary>
    public ImageFormatCriterion(StoredImageFormatSelection selection)
    {
        if (!Enum.IsDefined(selection)) throw new ArgumentOutOfRangeException(nameof(selection));
        Selection = selection;
    }
}
