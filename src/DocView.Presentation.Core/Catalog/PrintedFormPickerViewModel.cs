using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Состояние SelectPrintingFormDialog, независимое от интерфейса: отфильтрованный справочник типов и выбор форм по точному имени.</summary>
/// <remarks>WPF owns and awaits commands. Two latest-operation slots bound reads to one per directory and suppress
/// superseded completions. Input/filter edits reset the type restriction; explicitly choosing a type ignores
/// the text filter for its form list, matching the source. Changing the form page clears its selection.
/// Shutdown cancels and drains both slots. Reads never alter the query XML or persisted Found set.</remarks>
public sealed class PrintedFormPickerViewModel(CatalogBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation typeLoad = new(), formLoad = new();
    private string text = "";
    private bool inTypes = true, inForms = true;
    /// <summary>Текущая ограниченная страница типов; записи являются наблюдениями, а не выдачей полномочий.</summary>
    public IReadOnlyList<LookupEntry> Types { get; private set; } = [];
    /// <summary>Текущая ограниченная страница форм с точными именами.</summary>
    public IReadOnlyList<LookupEntry> Forms { get; private set; } = [];
    /// <summary>Выбранные формы текущей страницы; заменяются целиком явным выбором View.</summary>
    public IReadOnlyList<LookupEntry> Selected { get; private set; } = [];
    /// <summary>Явно выбранный тип; null означает все доступные имена форм.</summary>
    public int? TypeId { get; private set; }
    /// <summary>Текущее смещение страницы справочника типов.</summary>
    public int TypeOffset { get; private set; }
    /// <summary>Текущее смещение страницы справочника форм.</summary>
    public int FormOffset { get; private set; }
    /// <summary>Результат проверки следующей страницы типов.</summary>
    public bool HasMoreTypes { get; private set; }
    /// <summary>Результат проверки следующей страницы форм.</summary>
    public bool HasMoreForms { get; private set; }
    /// <summary>Загружается замена типов; устаревшие строки выбирать нельзя.</summary>
    public bool TypesBusy { get; private set; }
    /// <summary>Загружается замена форм; подтверждение должно ждать.</summary>
    public bool FormsBusy { get; private set; }
    /// <summary>Безопасная ошибка или состояние справочника; никогда не содержит SQL или настройки подключения.</summary>
    public string Status { get; private set; } = "Выберите печатные формы.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Применяет буквальный ввод и две исходные области фильтра; оба чтения принадлежат возвращаемой задаче.</summary>
    public Task FilterAsync(string value, bool types, bool forms)
    {
        text = value; inTypes = types; inForms = forms; TypeId = null;
        return Task.WhenAll(ReadTypesAsync(0), ReadFormsAsync(0));
    }
    /// <summary>Читает формы явно выбранного видимого типа; устаревшие или недоступные наблюдения типа отклоняются.</summary>
    public Task SelectTypeAsync(LookupEntry type)
    {
        if (TypesBusy || !Types.Contains(type)) return Task.CompletedTask;
        TypeId = type.Id; return ReadFormsAsync(0);
    }
    /// <summary>Перемещается на одну ограниченную страницу справочника. Переход форм очищает только выбор формы, а не родительский черновик.</summary>
    public Task PageAsync(bool types, int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        int offset = types ? TypeOffset : FormOffset;
        if ((types ? TypesBusy : FormsBusy) || direction < 0 && offset == 0 || direction > 0 && !(types ? HasMoreTypes : HasMoreForms)) return Task.CompletedTask;
        int next = Math.Max(0, offset + direction * 100);
        return types ? ReadTypesAsync(next) : ReadFormsAsync(next);
    }
    /// <summary>Принимает только идентификаторы, ещё присутствующие на текущей завершённой странице.</summary>
    public void Select(IEnumerable<LookupEntry> entries)
    {
        if (FormsBusy) return;
        var selected = entries.Distinct().ToArray();
        if (selected.Any(e => !Forms.Contains(e))) throw new ArgumentException("Selection is not in the current form page.");
        Selected = Array.AsReadOnly(selected); Changed();
    }
    /// <summary>Возвращает копии точных имён только после допустимого явного выбора; родительский редактор решает, как их применить.</summary>
    public IReadOnlyList<string> Accept()
    {
        if (FormsBusy || Selected.Count == 0) throw new InvalidOperationException("Выберите печатную форму.");
        return Array.AsReadOnly(Selected.Select(x => x.Caption).ToArray());
    }
    private Task ReadTypesAsync(int offset)
    {
        string filter = inTypes ? text : ""; Types = []; HasMoreTypes = false;
        return typeLoad.RunAsync(ct => browser.PrintableTypesAsync(filter, new(offset), ct), result =>
        { Types = result.Items; TypeOffset = offset; HasMoreTypes = result.HasMore; Changed(); },
        _ => { Status = "Список типов недоступен."; Changed(); }, busy => { TypesBusy = busy; Changed(); });
    }
    private Task ReadFormsAsync(int offset)
    {
        int? type = TypeId; string filter = type is null && inForms ? text : "";
        Forms = []; Selected = []; HasMoreForms = false; Status = "Загрузка печатных форм…";
        return formLoad.RunAsync(ct => browser.PrintedFormsAsync(type, filter, new(offset), ct), result =>
        { Forms = result.Items; FormOffset = offset; HasMoreForms = result.HasMore; Status = "Выберите печатные формы."; Changed(); },
        _ => { Status = "Список печатных форм недоступен."; Changed(); }, busy => { FormsBusy = busy; Changed(); });
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Делаем оба справочника недействительными до ожидания: медленное чтение типа не должно оставлять формы публикуемыми после закрытия.
        var types = typeLoad.DisposeAsync().AsTask();
        var forms = formLoad.DisposeAsync().AsTask();
        await Task.WhenAll(types, forms);
    }
}
