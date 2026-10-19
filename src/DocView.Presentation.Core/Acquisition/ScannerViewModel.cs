using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owns explicit scanner selection/capture and the awaited incoming review, without device or UI APIs.</summary>
public sealed class ScannerViewModel(IScannerDeviceAdapter scanner,
    Func<IScannerCaptureBatch, CancellationToken, Task> review) : OwnedFeatureViewModel
{
    private ScannerDevice? device;
    private ScannerItem? item;
    private IScannerCaptureBatch? batch;
    /// <summary>Currently connected scanner choices.</summary>
    public IReadOnlyList<ScannerDevice> Devices { get; private set; } = [];
    /// <summary>Fresh items of the selected device only.</summary>
    public IReadOnlyList<ScannerItem> Items { get; private set; } = [];
    /// <summary>Selection changes invalidate prior item/configuration authority.</summary>
    public ScannerDevice? Device
    {
        get => device;
        set { if (IsBusy || value == device) return; device = value; item = null; Items = []; Changed(); }
    }
    /// <summary>Exact selected transfer item, never inferred from index zero.</summary>
    public ScannerItem? Item { get => item; set { if (IsBusy) return; item = value; Changed(); } }
    /// <summary>Bounded maximum scanned page count.</summary>
    public string MaximumPages { get; set; } = "1";
    /// <summary>Blank retains actual driver resolution.</summary>
    public string DpiX { get; set; } = "";
    /// <summary>Blank retains actual driver resolution.</summary>
    public string DpiY { get; set; } = "";
    /// <summary>Explicit source/duplex selection; default preserves driver settings.</summary>
    public ScannerFeedMode Feed { get; set; }
    /// <summary>Refreshes discovery only, without connecting to or scanning a device.</summary>
    public Task RefreshAsync() => RunAsync(async token =>
    {
        Devices = await scanner.ListAsync(token); device = null; item = null; Items = [];
        Status = Devices.Count == 0 ? "Сканеры не найдены." : "Выберите сканер и получите его параметры.";
    });
    /// <summary>Connects only to the explicitly chosen device to read transfer capabilities.</summary>
    public Task ReadItemsAsync() => RunAsync(async token =>
    {
        var selected = device;
        if (selected is null || !Devices.Contains(selected)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        Items = await scanner.ReadItemsAsync(selected.Id, token); item = null;
        Status = Items.Count == 0 ? "Нет доступного источника сканирования." : "Выберите источник. Пустой DPI сохраняет настройки сканера.";
    });
    /// <summary>Captures immutable settings and holds all pages through explicit review/import completion.</summary>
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
    /// <summary>Cancels/drains capture/review, then retries any retained batch cleanup.</summary>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (batch is not null) { await batch.DisposeAsync(); batch = null; }
    }
    private static int? Dpi(string text) => string.IsNullOrWhiteSpace(text) ? null :
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value :
        throw new DeliveryRefusalException(DeliveryIssue.Invalid);
}
