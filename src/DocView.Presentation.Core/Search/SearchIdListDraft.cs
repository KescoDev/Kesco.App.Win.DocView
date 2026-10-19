using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Отдельный исходный список редактора идентификаторов документов, сохраняющий импортированные элементы вместо незаметной фильтрации.</summary>
/// <remarks>Source КодДокументаSearchForm supplies Add/Delete/single-row selection and prepends pending text on OK.
/// DIV-041 retains ten-digit Int32 identities and malformed imported tokens for explicit correction/review.
/// This model never executes a search, parses XML, grants access or drops a condition.</remarks>
public sealed class SearchIdListDraft
{
    private readonly string original;
    private readonly List<string> items;
    private bool changed;
    /// <summary>Текущий снимок отображения; элементы могут быть неверными, и View не должен их скрывать.</summary>
    public IReadOnlyList<string> Items => items.AsReadOnly();
    /// <summary>Незафиксированное поле ввода; отмена отбрасывает его вместе со всем черновиком.</summary>
    public string Pending { get; set; } = "";
    /// <summary>Копирует ограниченный CSV без изменения пробелов, дубликатов, пустых или неверных импортированных элементов.</summary>
    public SearchIdListDraft(string value)
    {
        if (value.Length > 110000) throw new ArgumentException("Слишком большой список кодов.");
        original = value; items = value.Length == 0 ? [] : [.. value.Split(',')];
        if (items.Count > 10000) throw new ArgumentException("Не более 10000 кодов документов.");
    }
    /// <summary>Однократно добавляет новый допустимый точный идентификатор; повторное добавление сохраняет ожидающий текст, как в исходной системе.</summary>
    public void Add()
    {
        string id = ValidPending();
        if (items.Contains(id, StringComparer.Ordinal)) return;
        if (items.Count >= 10000) throw new ArgumentException("Не более 10000 кодов документов.");
        items.Add(id); Pending = ""; changed = true;
    }
    /// <summary>Удаляет только выбранный элемент; неверные импортированные элементы также требуют этого явного действия.</summary>
    public void Remove(int index)
    {
        if (index < 0 || index >= items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        items.RemoveAt(index); changed = true;
    }
    /// <summary>При отсутствии изменений возвращает точный исходный CSV, иначе исходный список с ожидающим вводом в начале без незаметной очистки неверных элементов.</summary>
    public string Value()
    {
        if (string.IsNullOrWhiteSpace(Pending))
        {
            if (items.Count == 0) throw new ArgumentException("Укажите код документа.");
            return changed ? string.Join(',', items) : original;
        }
        string id = ValidPending();
        if (!changed && items.Count > 0 && items[0] == id && items.Count(x => x == id) == 1) return original;
        var result = new[] { id }.Concat(items.Where(x => x != id)).ToArray();
        if (result.Length > 10000) throw new ArgumentException("Не более 10000 кодов документов.");
        return string.Join(',', result);
    }
    private string ValidPending()
    {
        string value = Pending.Replace(".", "", StringComparison.Ordinal).Trim();
        if (value.Length is < 1 or > 10 || value[0] is < '1' or > '9' || value.Any(x => x is < '0' or > '9') ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
            throw new ArgumentException("Укажите положительный код документа в диапазоне Int32.");
        return value;
    }
}
