namespace DocView.Application;

/// <summary>Явный выбор подачи сканера; Default сохраняет обнаруженную настройку устройства.</summary>
public enum ScannerFeedMode
{
    /// <summary>Не меняет выбранный источник устройства и порядок страниц.</summary>
    Default,
    /// <summary>Получает одно изображение с планшета.</summary>
    Flatbed,
    /// <summary>Получает страницы из податчика в порядке устройства.</summary>
    Feeder,
    /// <summary>Получает лицевую и оборотную стороны из податчика, начиная с лицевой, только при поддержке устройства.</summary>
    DuplexFrontFirst
}

/// <summary>Закрытый идентификатор устройства, отображаемый только при выборе сканера.</summary>
public sealed record ScannerDevice(string Id, string Name)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerDevice);
}

/// <summary>Явный запрос сканирования с ограничениями. При null в DPI сохраняется разрешение драйвера; значение исходной реализации не выдумывается.</summary>
public sealed record ScannerCapture(string DeviceId, string ItemId, int MaximumPages,
    ScannerFeedMode Feed = ScannerFeedMode.Default, int? DpiX = null, int? DpiY = null)
{
    /// <summary>Отклоняет неверные запросы и превышение ограничений до обращения к устройству.</summary>
    public bool IsValid() => DeviceId is { Length: > 0 and <= 1024 } && ItemId is { Length: > 0 and <= 1024 }
        && MaximumPages is > 0 and <= 100 && Enum.IsDefined(Feed)
        && (DpiX is null || DpiX is >= 50 and <= 2400) && (DpiY is null || DpiY is >= 50 and <= 2400)
        && (Feed != ScannerFeedMode.Flatbed || MaximumPages == 1)
        && (Feed != ScannerFeedMode.DuplexFrontFirst || MaximumPages % 2 == 0);
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerCapture);
}

/// <summary>Фактический идентификатор и текущие настройки устройства для элемента передачи.</summary>
public sealed record ScannerItem(string Id, string Name, int? DpiX, int? DpiY, bool CanSelectFeed)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerItem);
}

/// <summary>Безопасные метаданные результата одной закрытой передачи TIFF; страницы сохраняют порядок драйвера.</summary>
public sealed record ScannerTransferFile(string Name, int FirstPage, int PageCount, long Bytes)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerTransferFile);
}

/// <summary>Явная граница устройства; получение страниц отделено от обнаружения устройств и импорта в архив.</summary>
public interface IScannerDeviceAdapter
{
    /// <summary>Перечисляет сканеры, не начиная сканирование.</summary>
    ValueTask<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken token);
    /// <summary>Читает элементы передачи и настройки выбранного устройства по умолчанию.</summary>
    ValueTask<IReadOnlyList<ScannerItem>> ReadItemsAsync(string deviceId, CancellationToken token);
    /// <summary>Получает полный упорядоченный набор; отмена или ошибка не превращаются в неявный частичный успех.</summary>
    ValueTask<IScannerCaptureBatch> CaptureAsync(ScannerCapture request, CancellationToken token);
}

/// <summary>Владеет полученным результатом до явного просмотра или импорта; архив автоматически не изменяет.</summary>
public interface IScannerCaptureBatch : IAsyncDisposable
{
    /// <summary>Порядок передачи устройства, независимый от сортировки отображаемого каталога.</summary>
    IReadOnlyList<ScannerTransferFile> Files { get; }
    /// <summary>Удерживаемые для чтения источники, заимствуемые существующими операциями приёма и сохранения.</summary>
    IIncomingFileSource Source { get; }
}
