using System.Globalization;
using System.Text;

namespace DocView.Presentation.Core;

/// <summary>Независимый от среды ввод диапазона только по метаданным для исходной панели нескольких страниц.</summary>
public sealed partial class DocumentEditorViewModel
{
    /// <summary>Форматирует текущие номера включённых страниц в компактные диапазоны с единицы; пиксели изображения не читает.</summary>
    public string GetSelectedPageRanges()
    {
        if (projection is null) return "";
        var result = new StringBuilder(); int start = -1;
        for (int i = 0; i <= projection.Included.Length; i++)
        {
            bool selected = i < projection.Included.Length && selection.Contains(projection.Included[i]);
            if (selected && start < 0) start = i;
            if (!selected && start >= 0)
            {
                if (result.Length > 0) result.Append(',');
                result.Append(start + 1);
                if (i - start > 1) result.Append('-').Append(i);
                start = -1;
            }
        }
        return result.ToString();
    }

    /// <summary>Атомарно применяет ограниченный исходный ввод с запятыми и диапазонами к выбору этого представления без истории и ввода-вывода.</summary>
    /// <remarks>Like SelectMultipleHandler, clips range ends, ignores out-of-range single values, and treats
    /// three or more hyphen-separated values as singles. A difference array bounds work by input plus page count,
    /// even for many overlapping ranges. Invalid text retains the prior selection. Active page is preserved.</remarks>
    public bool TrySelectPageRanges(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!CanNavigate || projection is null) return false;
        if (text.Length > 65536) return Invalid();
        int count = projection.Included.Length;
        var edges = new int[count + 1];
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var pieces = part.Split('-', StringSplitOptions.RemoveEmptyEntries);
            var values = new long[pieces.Length];
            if (pieces.Length == 0) return Invalid();
            for (int i = 0; i < pieces.Length; i++)
                if (!long.TryParse(pieces[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i])) return Invalid();
            if (values.Length == 2)
            {
                if (values[1] < values[0]) continue;
                Add(Math.Max(1, values[0]), Math.Min(count, values[1]));
            }
            else foreach (long value in values) Add(value, value);
        }
        var selected = new List<Guid>(); int depth = 0;
        for (int i = 0; i < count; i++) { depth += edges[i]; if (depth > 0) selected.Add(projection.Included[i]); }
        SetSelection(selected, activePage);
        status = IsDirty ? "Есть несохранённые изменения изображения." : "Изображение не изменено."; Changed(); return true;

        void Add(long first, long last)
        { if (first >= 1 && first <= last && last <= count) { edges[(int)first - 1]++; edges[(int)last]--; } }
        bool Invalid() { status = "Введите номера страниц, например: 1,3-5."; Changed(); return false; }
    }

    /// <summary>Выбирает все включённые страницы либо дополнение текущего выбора, сохраняя активную страницу и черновик.</summary>
    public void SelectIncludedPages(bool invert = false)
    {
        if (!CanNavigate || projection is null) return;
        SetSelection(invert ? projection.Included.Where(id => !selection.Contains(id)).ToArray() : projection.Included, activePage);
    }
}
