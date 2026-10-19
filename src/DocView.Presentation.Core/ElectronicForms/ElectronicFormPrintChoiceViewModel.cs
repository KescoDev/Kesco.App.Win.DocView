using System.Collections.Immutable;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Фактическая исходная форма выбора шаблона печати, отдельная от маршрута просмотра и создания сохранённой формы.</summary>
public sealed class ElectronicFormPrintChoiceViewModel(ImmutableArray<ElectronicFormPrintTemplate> templates,
    Func<ElectronicFormPrintTemplate, bool> supported, Func<ElectronicFormPrintTemplate, CancellationToken, Task> open,
    Func<ElectronicFormPrintTemplate, string?>? unavailableReason = null)
    : OwnedFeatureViewModel
{
    private ElectronicFormPrintTemplate? selected;
    private bool opened;
    /// <summary>Точные зафиксированные исходные строки. Пустой каталог остаётся недоступным без создания вымышленного шаблона.</summary>
    public ImmutableArray<ElectronicFormPrintTemplate> Templates => templates;
    /// <summary>Фактический исходный шаблон, выбранный пользователем; выбор не даёт прав транспорта.</summary>
    public ElectronicFormPrintTemplate? Selected
    {
        get => selected;
        set
        {
            if (IsBusy || opened || value is not null && !templates.Contains(value)) return;
            selected = value; Status = value is null ? "Выберите печатную форму." : supported(value)
                ? "Выбрана печатная форма. Следующий шаг — подготовка и настройки принтера."
                : unavailableReason?.Invoke(value) ?? "Для этой формы не подключён исходный renderer. HTML требует print-template adapter; настройте Report2005 для отчётной формы."; Changed();
        }
    }
    /// <summary>Без повторной отправки при занятости и без разрешённого неподдерживаемого действия, не дающего результата.</summary>
    public bool CanOpen => !IsBusy && !opened && selected is not null && supported(selected);
    /// <summary>Фиксирует выбранную строку до ожидания; закрытие и отмена дожидаются фактической отрисовки и создания.</summary>
    public Task OpenAsync()
    {
        if (!CanOpen || selected is not { } captured) return Task.CompletedTask;
        return RunAsync(async token => { await open(captured, token); opened = true; Status = "Открыты настройки печати. Отправка на принтер ещё не выполнена."; });
    }
}
