namespace DocView.Imaging.Contracts;

/// <summary>Замкнутые диагностические результаты без идентификаторов драйвера и произвольного текста системных исключений.</summary>
public enum PreviewAccelerationOutcome
{
    /// <summary>Операция GPU не запрашивалась.</summary>
    NotAttempted,
    /// <summary>Фактическая проверка оборудования успешна, последнее рисование завершилось чтением результата GPU.</summary>
    Gpu,
    /// <summary>Совместимый контекст отсутствовал либо инициализация или проверка завершилась ошибкой.</summary>
    CpuUnavailable,
    /// <summary>Ускорение явно отключено владельцем рабочего процесса.</summary>
    CpuDisabled,
    /// <summary>Операция превысила пределы текстур или целей устройства.</summary>
    CpuSizeLimit,
    /// <summary>Ранее работавший GPU отказал и остаётся отключённым на срок данного средства отрисовки.</summary>
    CpuDeviceFailure
}
