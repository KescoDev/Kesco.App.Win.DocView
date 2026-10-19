using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Формат хранения существующего поля редактора; выбор не меняет его до явного применения.</summary>
public enum LookupValueFormat
{
    /// <summary>Целочисленные идентификаторы через запятую.</summary>
    Ids,
    /// <summary>Идентификаторы типов с отдельно сохраняемыми признаками раскрытия S/C.</summary>
    Types,
    /// <summary>Пары идентификатора и подписи через точку с запятой по правилам прежней системы.</summary>
    Pairs,
    /// <summary>Точные имена печатных форм через точку с запятой.</summary>
    Names
}
/// <summary>Одно выбранное значение; отсутствующие записи остаются явными и не заменяются первым результатом.</summary>
public sealed class LookupSelection : INotifyPropertyChanged
{
    private bool descendants, similar;
    private string caption;
    /// <summary>Исходный идентификатор; отсутствует только у критерия по одному имени, когда запись каталога недоступна.</summary>
    public int? Id { get; }
    /// <summary>Имя из каталога или сохранённый неизвестный идентификатор либо имя; имена не попадают в рабочий журнал.</summary>
    public string Caption { get => caption; internal set { if (caption == value) return; caption = value; PropertyChanged?.Invoke(this, new(nameof(Caption))); PropertyChanged?.Invoke(this, new(nameof(DisplayCaption))); } }
    /// <summary>Исходное выражение списка типов с явными вариантами раскрытия этой строки.</summary>
    public string DisplayCaption => Caption + (Descendants ? " (c уточнениями)" : "") + (Similar ? " (включая похожие типы)" : "");
    /// <summary>Текущая загруженная страница каталога содержит выбранное значение; отсутствие не доказывает удаление.</summary>
    public bool Observed { get; internal set; }
    /// <summary>Включает вложенные типы документов; признак сохраняется для каждого идентификатора отдельно.</summary>
    public bool Descendants { get => descendants; set { descendants = value; PropertyChanged?.Invoke(this, new(nameof(Descendants))); PropertyChanged?.Invoke(this, new(nameof(DisplayCaption))); } }
    /// <summary>Включает синонимы типа независимо от потомков.</summary>
    public bool Similar { get => similar; set { similar = value; PropertyChanged?.Invoke(this, new(nameof(Similar))); PropertyChanged?.Invoke(this, new(nameof(DisplayCaption))); } }
    /// <summary>Фиксирует исходные признаки выбора для отдельного черновика.</summary>
    public LookupSelection(int? id, string caption, bool descendants = false, bool similar = false)
    { Id = id; this.caption = caption; this.descendants = descendants; this.similar = similar; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Повторно используемая переносимая форма выбора с ограниченным поиском по требованию и отдельным черновиком выбора.</summary>
/// <remarks>Used by B08 criteria and B09 preferences/share. No editor mutation occurs until BuildValue/Apply.
/// Original text survives untouched drafts and cancellation. Each new read cancels/replaces its predecessor;
/// errors cannot masquerade as empty catalogs. The owning dialog awaits tasks and disposes this load slot.</remarks>
public sealed class LookupViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CatalogBrowser browser;
    private readonly LatestOperation load = new();
    private readonly LatestOperation names = new();
    private readonly string original;
    private bool dirty;
    private string search = "";
    /// <summary>Контракт чтения каталога, отдельный от кодирования поля.</summary>
    public LookupKind Kind { get; }
    /// <summary>Существующий контракт сериализации критерия.</summary>
    public LookupValueFormat Format { get; }
    /// <summary>Формы выбора одного значения заменяют его только после явного выбора.</summary>
    public bool Multiple { get; }
    /// <summary>Одна ограниченная страница каталога; для всплывающего окна полный справочник не загружается.</summary>
    public IReadOnlyList<LookupEntry> Items { get; private set; } = [];
    /// <summary>Отдельные значения, включая недоступные идентификаторы и имена исходного критерия.</summary>
    public ObservableCollection<LookupSelection> Selected { get; } = [];
    /// <summary>Текущее смещение страницы имён.</summary>
    public int Offset { get; private set; }
    /// <summary>Возможность просмотра следующей страницы имён каталога.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Выполняется текущая заменяющая загрузка.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Безопасные сведения об ошибке или выборе; неоднозначный ввод остаётся исходным до явного редактирования.</summary>
    public string Status { get; private set; } = "Выберите значение. Недоступные исходные коды сохраняются.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Создаёт отдельную форму выбора из поля без обращения к базе данных.</summary>
    public LookupViewModel(CatalogBrowser browser, LookupKind kind, string value, LookupValueFormat format = LookupValueFormat.Ids, bool multiple = true)
    {
        this.browser = browser; Kind = kind; Format = format; Multiple = multiple; original = value;
        foreach (var item in Parse(value)) Attach(item);
    }
    /// <summary>Запрашивает первую ограниченную страницу буквального поиска; более новый запрос делает устаревшее завершение недействительным.</summary>
    public Task SearchAsync(string text) { search = text; return ReadAsync(0); }
    /// <summary>Перемещается по именам, не меняя черновик выбора или исходный ввод.</summary>
    public Task PageAsync(int direction) => direction is -1 or 1 ? ReadAsync(direction < 0 ? Math.Max(0, Offset - 100) : HasMore ? checked(Offset + 100) : Offset) : Task.CompletedTask;
    private Task ReadAsync(int offset) => load.RunAsync(token => browser.LookupAsync(Kind, search, new(offset), token), page =>
    {
        Items = page.Items; Offset = offset; HasMore = page.HasMore;
        foreach (var selected in Selected)
        {
            var item = Items.FirstOrDefault(x => selected.Id is { } id ? x.Id == id : x.Caption == selected.Caption);
            selected.Observed = item is not null;
            if (item is not null) selected.Caption = item.Caption;
        }
        Status = "Справочник загружен. Выбор ещё не применён."; Changed();
    }, _ => { Status = "Справочник недоступен. Исходный выбор сохранён."; Changed(); }, busy => { IsBusy = busy; Changed(); });
    /// <summary>Явно выбирает видимый идентификатор; сброс страницы никогда не выбирает первую строку автоматически.</summary>
    public void Add(LookupEntry item)
    {
        if (!Items.Contains(item)) throw new ArgumentException("Value is not in current lookup page.");
        if (!Multiple && Selected.Count == 1 && (Format == LookupValueFormat.Names ? Selected[0].Caption == item.Caption : Selected[0].Id == item.Id)) return;
        if (!Multiple) { foreach (var old in Selected) old.PropertyChanged -= Edited; Selected.Clear(); }
        if (Selected.Any(x => Format == LookupValueFormat.Names ? x.Caption == item.Caption : x.Id == item.Id)) return;
        Attach(new(item.Id, item.Caption) { Observed = true }); dirty = true; Changed();
    }
    /// <summary>Создаёт принадлежащую модели форму выбора исходного типа; результат является отдельным наблюдением справочника, а не выдачей прав.</summary>
    public DocumentTypePickerViewModel CreateTypePicker()
    { if (Kind != LookupKind.DocumentType || Format != LookupValueFormat.Types) throw new InvalidOperationException("Not a document-type field."); return new(browser); }
    /// <summary>Добавляет возвращённую тройку идентификатора и признаков без правки подстрок регулярными выражениями и без потери более широких дублирующих выборов.</summary>
    /// <remarks>Called only after the owned chooser closes with OK. Search execution re-resolves types authoritatively;
    /// exact duplicates are no-ops and retain the original XML spelling until another explicit edit.</remarks>
    public void AddType(DocumentTypeLookupChoice choice)
    {
        if (Kind != LookupKind.DocumentType || Format != LookupValueFormat.Types || choice.Entry.Id <= 0 || string.IsNullOrEmpty(choice.Entry.Caption)) throw new ArgumentException("Invalid type choice.");
        var existing = Selected.FirstOrDefault(x => x.Id == choice.Entry.Id && x.Descendants == choice.Descendants && x.Similar == choice.Similar);
        if (existing is not null) { existing.Caption = choice.Entry.Caption; existing.Observed = true; Changed(); return; }
        if (!Multiple) { foreach (var old in Selected) old.PropertyChanged -= Edited; Selected.Clear(); }
        Attach(new(choice.Entry.Id, choice.Entry.Caption, choice.Descendants, choice.Similar) { Observed = true }); dirty = true; Changed();
    }
    /// <summary>Определяет только имена видимых выбранных типов, не более 100; ошибки и удалённые идентификаторы сохраняют явные исходные записи черновика.</summary>
    public Task ResolveTypeNamesAsync(IEnumerable<LookupSelection> visible)
    {
        if (Kind != LookupKind.DocumentType || Format != LookupValueFormat.Types) throw new InvalidOperationException("Not a document-type field.");
        var captured = visible.Where(Selected.Contains).Take(100).ToArray(); var ids = captured.Where(x => x.Id is > 0).Select(x => x.Id!.Value).Distinct().ToArray();
        return names.RunAsync(ct => browser.TypeNamesAsync(ids, ct), items =>
        {
            foreach (var item in captured.Where(Selected.Contains)) { var found = items.FirstOrDefault(x => x.Id == item.Id); item.Observed = found is not null; if (found is not null) item.Caption = found.Caption; }
            Status = "Имена выбранных типов загружены. Выбор ещё не применён."; Changed();
        },
        _ => { Status = "Имена типов недоступны. Исходные коды сохранены."; Changed(); }, _ => { });
    }
    /// <summary>Явно удаляет одно зафиксированное значение, включая отсутствующий идентификатор; поле редактора пока не меняется.</summary>
    public void Remove(LookupSelection item) { if (Selected.Remove(item)) { item.PropertyChanged -= Edited; dirty = true; Changed(); } }
    /// <summary>Явный пустой выбор; отмена возвращает вызывающему неизменённое исходное поле.</summary>
    public void Clear() { foreach (var item in Selected) item.PropertyChanged -= Edited; Selected.Clear(); dirty = true; Changed(); }
    /// <summary>Сериализует только после явного применения; неизменённый черновик возвращает точный исходный ввод.</summary>
    public string BuildValue()
    {
        if (!dirty) return original;
        if (Selected.Count > 10000) throw new ArgumentException("Too many selected values.");
        if (Format == LookupValueFormat.Names)
        { if (Selected.Any(x => x.Caption.Contains(';'))) throw new ArgumentException("Имя формы содержит разделитель и не представимо исходным форматом."); return string.Join(';', Selected.Select(x => x.Caption)); }
        if (Selected.Any(x => x.Id is null)) throw new ArgumentException("Выбранное значение не имеет кода.");
        if (Format == LookupValueFormat.Pairs && Selected.Any(x => x.Caption.Contains(';'))) throw new ArgumentException("Название содержит разделитель и не представимо исходным форматом. Исходное значение сохранено.");
        return Format == LookupValueFormat.Pairs ? string.Join(';', Selected.SelectMany(x => new[] { x.Id!.Value.ToString(CultureInfo.InvariantCulture), x.Caption }))
            : string.Join(',', Selected.Select(x => x.Id!.Value.ToString(CultureInfo.InvariantCulture) + (Format == LookupValueFormat.Types ? (x.Similar ? "S" : "") + (x.Descendants ? "C" : "") : "")));
    }
    private void Attach(LookupSelection item) { item.PropertyChanged += Edited; Selected.Add(item); }
    private void Edited(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName is not (nameof(LookupSelection.Descendants) or nameof(LookupSelection.Similar))) return; dirty = true; Changed(); }
    /// <summary>Сохраняет устаревшие идентификаторы, признаки и неверные элементы как видимые удаляемые записи черновика; нетронутый ввод возвращается точно в исходном виде.</summary>
    private IEnumerable<LookupSelection> Parse(string value)
    {
        if (value.Length == 0) yield break;
        if (Format == LookupValueFormat.Names) { foreach (string name in value.Split(';')) yield return new(null, name); yield break; }
        string[] parts = value.Split(Format == LookupValueFormat.Pairs ? ';' : ','); int step = Format == LookupValueFormat.Pairs ? 2 : 1;
        for (int i = 0; i < parts.Length; i += step)
        {
            string text = parts[i]; string number = Format == LookupValueFormat.Types ? text.TrimEnd('S', 'C') : text;
            if (!int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || id < 0 || id == 0 && Kind != LookupKind.CurrentOrganization || Format == LookupValueFormat.Pairs && i + 1 >= parts.Length)
            { yield return new(null, text + " (недопустимое исходное значение)"); continue; }
            string caption = Format == LookupValueFormat.Pairs && i + 1 < parts.Length ? parts[i + 1] : $"Код {id} (ещё не загружен)";
            yield return new(id, caption, Format == LookupValueFormat.Types && text.Contains('C'), Format == LookupValueFormat.Types && text.Contains('S'));
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Отменяем оба наблюдения до ожидания, чтобы медленный каталог не оставил публикацию имён области просмотра активной.
        var directory = load.DisposeAsync().AsTask();
        var captions = names.DisposeAsync().AsTask();
        await Task.WhenAll(directory, captions);
    }
}

/// <summary>Метаданные соответствия критерия форме выбора; разбор и исполнение поля остаются в существующем конвейере Application/XML.</summary>
public static class SearchLookupCatalog
{
    /// <summary>Закрытое соответствие полей идентификаторов и имён; у текстовых полей и дат намеренно нет выбора из каталога.</summary>
    public static (LookupKind Kind, LookupValueFormat Format, bool Multiple)? Find(string name, string attribute)
    {
        if (name == "ЛицаКонтрагенты") return attribute switch
        {
            "value" => (LookupKind.Person, LookupValueFormat.Ids, true),
            "PersonArea" => (LookupKind.Territory, LookupValueFormat.Ids, false),
            "PersonOPForma" => (LookupKind.OrganizationForm, LookupValueFormat.Ids, false),
            "PersonUsers" => (LookupKind.Employee, LookupValueFormat.Pairs, true),
            "PersonThemes" => (LookupKind.PersonTheme, LookupValueFormat.Pairs, true),
            "PersonBusinessProject" => (LookupKind.BusinessProject, LookupValueFormat.Ids, false),
            _ => null
        };
        if (attribute is not ("value" or "value2")) return null;
        if (name is "ТипДокумента" or "ТипОснования" or "НетТипаОснования" or "ТипВытекающего" or "НетТипаВытекающего") return (LookupKind.DocumentType, LookupValueFormat.Types, true);
        if (name is "ПечатнаяФорма" or "ОтсутствуетПечатнаяФорма") return (LookupKind.PrintedForm, LookupValueFormat.Names, true);
        if (name is "Image.Хранилище" or "Image.НеВХранилище") return (LookupKind.Storage, LookupValueFormat.Ids, false);
        if (name is "Image.Sing.ИмеетШтампы" or "Image.NoSing.НеИмеетШтампов") return (LookupKind.Stamp, LookupValueFormat.Ids, true);
        if (name.StartsWith("1C.", StringComparison.Ordinal)) return (LookupKind.Accounting, LookupValueFormat.Ids, false);
        if (name == "Transaction.ТипФиноперации") return (LookupKind.FinancialType, LookupValueFormat.Ids, false);
        if (name is "ВРаботе" or "Выполнен" or "Document.ChangedBy" || name.StartsWith("Message.", StringComparison.Ordinal) && name is not ("Message.FromTo.Date") && !name.EndsWith(".Date") && !name.EndsWith(".Text")
            || name is "Image.Сохранил" or "Image.ChangedBy" or "Image.ИзменилХранилище" or "Image.Sing.УстановленДСП"
            || name.StartsWith("EForm.ChangedBy", StringComparison.Ordinal) || name.StartsWith("EForm.LinkedToByCurator", StringComparison.Ordinal)
            || name.EndsWith(".Подписан", StringComparison.Ordinal) || name.EndsWith(".НеПодписан", StringComparison.Ordinal) || name.EndsWith(".ПодписанМной", StringComparison.Ordinal) || name.EndsWith(".НеПодписанМной", StringComparison.Ordinal)
            || name == "Image.Sing.Аннулировано" || name == "EForm.Sing.Выполнен" || name is "Image.SpreadOutWho" or "Image.NotSpreadOutWho")
            return (LookupKind.Employee, LookupValueFormat.Ids, name != "ВРаботе" && !name.EndsWith("Мной", StringComparison.Ordinal) && !name.EndsWith("Me", StringComparison.Ordinal) && !name.EndsWith(".Chief", StringComparison.Ordinal) && !name.EndsWith(".Employee", StringComparison.Ordinal));
        return null;
    }
}
