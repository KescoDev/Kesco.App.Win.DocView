using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Владеет явным выбором сканера, получением и ожидаемой проверкой входящего материала без API устройств или интерфейса.</summary>
public sealed class ScannerViewModel(IScannerDeviceAdapter scanner,
    Func<IScannerCaptureBatch, CancellationToken, Task> review) : OwnedFeatureViewModel
{
    private ScannerDevice? device;
    private ScannerItem? item;
    private IScannerCaptureBatch? batch;
    /// <summary>Сейчас подключённые варианты сканера.</summary>
    public IReadOnlyList<ScannerDevice> Devices { get; private set; } = [];
    /// <summary>Свежие элементы только выбранного устройства.</summary>
    public IReadOnlyList<ScannerItem> Items { get; private set; } = [];
    /// <summary>Изменения выбора делают прежние полномочия элементов и настроек недействительными.</summary>
    public ScannerDevice? Device
    {
        get => device;
        set { if (IsBusy || value == device) return; device = value; item = null; Items = []; Changed(); }
    }
    /// <summary>Точно выбранный элемент передачи, никогда не предполагаемый по нулевому индексу.</summary>
    public ScannerItem? Item { get => item; set { if (IsBusy) return; item = value; Changed(); } }
    /// <summary>Ограниченное максимальное число сканируемых страниц.</summary>
    public string MaximumPages { get; set; } = "1";
    /// <summary>Пустое значение сохраняет фактическое разрешение драйвера.</summary>
    public string DpiX { get; set; } = "";
    /// <summary>Пустое значение сохраняет фактическое разрешение драйвера.</summary>
    public string DpiY { get; set; } = "";
    /// <summary>Явный выбор источника и двустороннего режима; исходное значение сохраняет настройки драйвера.</summary>
    public ScannerFeedMode Feed { get; set; }
    /// <summary>Обновляет только обнаружение без подключения к устройству и сканирования.</summary>
    public Task RefreshAsync() => RunAsync(async token =>
    {
        Devices = await scanner.ListAsync(token); device = null; item = null; Items = [];
        Status = Devices.Count == 0 ? "Сканеры не найдены." : "Выберите сканер и получите его параметры.";
    });
    /// <summary>Подключается только к явно выбранному устройству для чтения возможностей передачи.</summary>
    public Task ReadItemsAsync() => RunAsync(async token =>
    {
        var selected = device;
        if (selected is null || !Devices.Contains(selected)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        Items = await scanner.ReadItemsAsync(selected.Id, token); item = null;
        Status = Items.Count == 0 ? "Нет доступного источника сканирования." : "Выберите источник. Пустой DPI сохраняет настройки сканера.";
    });
    /// <summary>Фиксирует неизменяемые настройки и удерживает все страницы до завершения явной проверки или импорта.</summary>
    public Task ScanAsync() => RunAsync(async token =>
    {
        if (batch is not null) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
        if (device is null || item is null || !Devices.Contains(device) || !Items.Contains(item)
            || !int.TryParse(MaximumPages, NumberStyles.None, CultureInfo.InvariantCulture, out int maximum))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var request = new ScannerCapture(device.Id, item.Id, maximum, Feed, Dpi(DpiX), Dpi(DpiY));
        if (!request.IsValid() || Feed != ScannerFeedMode.Default && !item.CanSelectFeed)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        batch = await scanner.CaptureAsync(request, token);
        try { await review(batch, token); Status = "Обработка полученных страниц завершена."; }
        finally { await batch.DisposeAsync(); batch = null; }
    });
    /// <summary>Отменяет и дожидается получения и проверки, затем повторяет оставшуюся очистку пакета.</summary>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (batch is not null) { await batch.DisposeAsync(); batch = null; }
    }
    private static int? Dpi(string text) => string.IsNullOrWhiteSpace(text) ? null :
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value :
        throw new DeliveryRefusalException(DeliveryIssue.Invalid);
}
