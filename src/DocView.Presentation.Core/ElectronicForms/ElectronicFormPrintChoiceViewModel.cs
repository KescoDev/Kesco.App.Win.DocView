using System.Collections.Immutable;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Actual source print-template chooser, separate from viewer route and persisted form creation.</summary>
public sealed class ElectronicFormPrintChoiceViewModel(ImmutableArray<ElectronicFormPrintTemplate> templates,
    Func<ElectronicFormPrintTemplate, bool> supported, Func<ElectronicFormPrintTemplate, CancellationToken, Task> open,
    Func<ElectronicFormPrintTemplate, string?>? unavailableReason = null)
    : OwnedFeatureViewModel
{
    private ElectronicFormPrintTemplate? selected;
    private bool opened;
    /// <summary>Exact captured source rows. Empty catalog stays unavailable rather than manufacturing a template.</summary>
    public ImmutableArray<ElectronicFormPrintTemplate> Templates => templates;
    /// <summary>User-selected actual source template; selection does not grant transport rights.</summary>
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
    /// <summary>No busy double-submit or unsupported enabled no-op.</summary>
    public bool CanOpen => !IsBusy && !opened && selected is not null && supported(selected);
    /// <summary>Captures the selected row before awaiting; close/cancel joins actual rendering and construction.</summary>
    public Task OpenAsync()
    {
        if (!CanOpen || selected is not { } captured) return Task.CompletedTask;
        return RunAsync(async token => { await open(captured, token); opened = true; Status = "Открыты настройки печати. Отправка на принтер ещё не выполнена."; });
    }
}
