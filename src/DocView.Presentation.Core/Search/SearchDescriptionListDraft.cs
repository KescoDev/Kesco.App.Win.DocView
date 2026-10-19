using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Отдельный список TextListSearchForm с исходными правилами добавления, замены, удаления и И/ИЛИ.</summary>
/// <remarks>DIV-011 preserves whitespace/punctuation instead of the source Trim/comma-to-space/regex rewriting.
/// Commas remain the existing list delimiter and are displayed as separate entries. Imported empty/invalid
/// entries remain visible until explicitly removed or reviewed. Pending edits affect an existing list only
/// through Add; as in source, OK uses pending text directly only when the list is empty.</remarks>
public sealed class SearchDescriptionListDraft
{
    private readonly string original;
    private readonly bool originalEvery;
    private readonly List<string> items;
    private bool changed;
    /// <summary>Снимок маркеров только для чтения; модель не скрывает неверные импортированные маркеры.</summary>
    public IReadOnlyList<string> Items => items.AsReadOnly();
    /// <summary>Выбранная позиция исходного списка либо -1 для новой записи.</summary>
    public int SelectedIndex { get; private set; } = -1;
    /// <summary>Отдельное текстовое поле, включая значимые пробелы.</summary>
    public string Pending { get; set; } = "";
    /// <summary>True означает И, false — прежнее значение ИЛИ по умолчанию.</summary>
    public bool Every { get; set; }
    /// <summary>Фиксирует исходный список описания через запятую без переписывания ради совместимости.</summary>
    public SearchDescriptionListDraft(SearchEditorOption option)
    {
        if (option.Name != "Описание") throw new ArgumentException("Expected the document description condition.");
        original = option.Attributes.GetValueOrDefault("value") ?? "";
        if (original.Length > 110000) throw new ArgumentException("Список текста слишком большой.");
        items = original.Length == 0 ? [] : [.. original.Split(',')];
        if (items.Count > 10000) throw new ArgumentException("Список текста слишком большой.");
        originalEvery = Every = string.Equals(option.Attributes.GetValueOrDefault("mode"), "and", StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>Копирует выбранный элемент в исходное поле ввода; само выделение не меняет список.</summary>
    public void Select(int index)
    {
        if (index < -1 || index >= items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        SelectedIndex = index; Pending = index < 0 ? "" : items[index];
    }
    /// <summary>Строит полный кандидат до публикации явной замены или добавления; повторы определяются точным совпадением строк.</summary>
    public void AddOrReplace()
    {
        if (Pending.Length == 0) throw new ArgumentException("Введите текст.");
        if (SelectedIndex >= 0 && items[SelectedIndex] == Pending) return;
        var incoming = Pending.Split(',');
        if (incoming.Any(x => x.Length == 0)) throw new ArgumentException("Между запятыми должен быть текст.");
        var next = items.ToList(); if (SelectedIndex >= 0) next.RemoveAt(SelectedIndex);
        foreach (var value in incoming) if (!next.Contains(value, StringComparer.Ordinal)) next.Add(value);
        if (next.Count > 128 || string.Join(',', next).Length > 4000) throw new ArgumentException("Не более 128 фрагментов и 4000 символов.");
        if (!next.SequenceEqual(items, StringComparer.Ordinal)) { items.Clear(); items.AddRange(next); changed = true; }
        SelectedIndex = -1; Pending = "";
    }
    /// <summary>Удаляет одну выделенную позицию, включая неверный импортированный маркер, только по явному действию пользователя.</summary>
    public void Remove()
    {
        if (SelectedIndex < 0) return;
        items.RemoveAt(SelectedIndex); SelectedIndex = -1; Pending = ""; changed = true;
    }
    /// <summary>Возвращает точный текст списка при отсутствии изменений и правит режим только при смене переключателя.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        string value = items.Count == 0 ? Pending : changed ? string.Join(',', items) : original;
        var patch = new Dictionary<string, string> { ["value"] = value };
        if (Every != originalEvery) patch["mode"] = Every ? "and" : "or";
        return patch;
    }
}
