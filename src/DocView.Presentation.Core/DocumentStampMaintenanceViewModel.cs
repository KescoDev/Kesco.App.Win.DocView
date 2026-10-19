using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Одна зафиксированная административная операция; записи с неизвестным исходом остаются видимыми и не допускают повтора.</summary>
public sealed class DocumentStampMaintenanceViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Guid intent = Guid.NewGuid();
    private readonly byte[] bmp;
    private string name = "", nameEn = "";
    private StampMaintenanceCatalogItem? selected;
    public DocumentStampMaintenanceViewModel(IDocumentStampMaintenanceStore store, int actor, byte[] bitmap,
        IReadOnlyList<StampMaintenanceCatalogItem> catalog, Func<CancellationToken, Task<bool>> authority, ILogger logger)
    {
        bmp = (byte[])bitmap.Clone(); Catalog = catalog.ToArray();
        var service = new DocumentStampMaintenanceService(store);
        Accept = new(async (_, token) =>
        {
            Result = await service.SaveAsync(intent, actor, Selected?.Id, Name, NameEn, bmp, authority, token);
            Status = Result.Outcome switch
            {
                StampMaintenanceOutcome.Completed => $"Штамп {Result.StampId} сохранён.",
                StampMaintenanceOutcome.Refused => "Права или исходное изображение изменились. Запись не начата.",
                _ => $"Штамп: {Result.StampId?.ToString() ?? "код не подтверждён"}. Последний подтверждённый шаг: {StageCaption(Result.Confirmed)}. Проверьте результат вручную; повторная запись отключена."
            };
            Changed();
        }, logger, _ => Result is null && Name.Trim().Length is > 0 and <= 50 && NameEn.Trim().Length is > 0 and <= 50);
    }
    public IReadOnlyList<StampMaintenanceCatalogItem> Catalog { get; }
    public string Name { get => name; set { name = value; Changed(); } }
    public string NameEn { get => nameEn; set { nameEn = value; Changed(); } }
    public StampMaintenanceCatalogItem? Selected
    {
        get => selected;
        set { if (value is not null && !Catalog.Contains(value)) throw new ArgumentException("Unknown catalog item."); selected = value; if (value is not null) { name = value.Name; nameEn = value.NameEn; } Changed(); }
    }
    public StampMaintenanceResult? Result { get; private set; }
    public string Status { get; private set; } = "Будет создан новый штамп с правами текущего сотрудника.";
    public AsyncUiCommand Accept { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() { PropertyChanged?.Invoke(this, new(null)); Accept.NotifyCanExecuteChanged(); }
    private static string StageCaption(StampMaintenanceStage stage) => stage switch
    {
        StampMaintenanceStage.Catalog => "сохранение изображения",
        StampMaintenanceStage.CreatorRights => "права создателя",
        StampMaintenanceStage.CreatorRule => "правило установки",
        StampMaintenanceStage.RussianName => "русское название",
        StampMaintenanceStage.EnglishName => "английское название",
        _ => "нет подтверждения"
    };
    public async ValueTask DisposeAsync() { await Accept.DisposeAsync(); Array.Clear(bmp); }
}
