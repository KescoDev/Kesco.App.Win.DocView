using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый от среды выбор диапазона или нескольких страниц SavePart по неизменяемому порядку идентификаторов включённых страниц.</summary>
/// <remarks>Created before B13 save review from the exact editor publication. One-based user page numbers
/// are resolved immediately to stable IDs; a later graph must not reinterpret this choice. No page pixels,
/// IO, tasks, editor mutation or resource ownership. The owning WPF/Avalonia dialog serializes edits.
/// This dialog rejects all-page SavePart, matching the source chooser; whole-document Save is separate.</remarks>
public sealed partial class DocumentSavePageSelectionViewModel : INotifyPropertyChanged
{
    private readonly ImmutableArray<Guid> included;
    private readonly HashSet<Guid> includedIds;
    private string from, to;
    private ImmutableArray<Guid> multiple;
    private bool multipleMode;
    private string multipleText;
    private bool multipleValid = true;

    /// <summary>Фиксирует порядок включённых страниц и по умолчанию выбирает текущую страницу с отсчётом от единицы без загрузки визуальных данных.</summary>
    public DocumentSavePageSelectionViewModel(DocumentEditingSnapshot source, Guid currentPage,
        ImmutableArray<Guid> initiallySelected)
    {
        ArgumentNullException.ThrowIfNull(source);
        _ = DocumentSaveGraphPolicy.Capture(source, new(source.Format, [], []));
        included = source.Pages.Where(page => page.IsIncluded).Select(page => page.Id).ToImmutableArray();
        includedIds = included.ToHashSet();
        int index = included.IndexOf(currentPage);
        if (index < 0 || initiallySelected.IsDefault || initiallySelected.Length > included.Length || initiallySelected.Any(id => !includedIds.Contains(id)) ||
            initiallySelected.Distinct().Count() != initiallySelected.Length)
            throw new ArgumentException("Invalid captured page chooser input.");
        SourceRevision = source.Revision;
        from = to = (index + 1).ToString(CultureInfo.InvariantCulture);
        multiple = Order(initiallySelected); multipleMode = !multiple.IsEmpty;
        multipleText = FormatMultiple();
        Refresh();
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Исходная версия графа, необходимая проверке подготовки сохранения в Application.</summary>
    public long SourceRevision { get; }
    /// <summary>Число текущих включённых зафиксированных страниц; логически удалённые страницы не имеют отображаемого номера.</summary>
    public int PageCount => included.Length;
    /// <summary>Исходный ввод первой страницы; недопустимый текст сохраняется для исправления без подмены.</summary>
    public string From => from;
    /// <summary>Исходный ввод последней страницы; включительный диапазон должен быть упорядочен и целиком находиться в снимке.</summary>
    public string To => to;
    /// <summary>Выбирает явный множественный выбор вместо непрерывного включительного диапазона.</summary>
    public bool MultipleMode => multipleMode;
    /// <summary>Исходный ввод с запятыми и диапазонами сохраняется даже при ошибке; постоянные идентификаторы публикуются только после полной проверки.</summary>
    public string MultipleText => multipleText;
    /// <summary>Текущие допустимые упорядоченные идентификаторы либо пустой массив, пока ввод нельзя принять.</summary>
    public ImmutableArray<Guid> SelectedPages { get; private set; } = [];
    /// <summary>Допускает только непустое собственное подмножество, сохраняя ограничение исходного выбора SavePart.</summary>
    public bool CanAccept => !SelectedPages.IsEmpty && SelectedPages.Length < PageCount;
    /// <summary>Краткое сообщение проверки для диалога по образцу источника без журналирования метаданных документа.</summary>
    public string Status { get; private set; } = "";

    /// <summary>Сохраняет исходный ввод диапазонов без обрезки пробелов, разбора с зависимостью от культуры и изменения редактора.</summary>
    public void SetRange(string first, string last)
    { ArgumentNullException.ThrowIfNull(first); ArgumentNullException.ThrowIfNull(last); from = first; to = last; Refresh(); }
    /// <summary>Переключает режим выбора, сохраняя оба черновика для последующего явного исправления.</summary>
    public void ChooseMultipleMode(bool enabled) { multipleMode = enabled; Refresh(); }
    /// <summary>Фиксирует явные постоянные идентификаторы страниц; повторы и неизвестные или исключённые страницы отклоняются атомарно.</summary>
    public void SetMultiple(ImmutableArray<Guid> ids)
    {
        if (ids.IsDefault || ids.Length > included.Length || ids.Any(id => !includedIds.Contains(id)) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Invalid captured multiple-page choice.");
        multiple = Order(ids); multipleText = FormatMultiple(); multipleValid = true; Refresh();
    }
    /// <summary>Сохраняет конечный исходный ввод и сопоставляет его объединение с зафиксированными включёнными страницами без обрезки и догадок.</summary>
    /// <exception cref="ArgumentException">Input exceeds the declared text limit; the previous draft remains unchanged.</exception>
    public void SetMultipleText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaximumMultipleTextCharacters) throw new ArgumentException("Page-selection text capacity exceeded.");
        multipleText = text; multipleValid = TryParseMultiple(text, out multiple); Refresh();
    }
    /// <summary>Возвращает принятый независимый выбор вывода; версия и полномочия остаются ответственностью Application.</summary>
    public DocumentSaveSelection Capture(EditingOutputFormat format, EditingOutputOptions? options = null)
    {
        if (!CanAccept) throw new InvalidOperationException("Choose a nonempty proper page subset.");
        var result = new DocumentSaveSelection(format, SelectedPages, [], options) { RetainPageRemainder = true }; result.Validate(); return result;
    }

    private ImmutableArray<Guid> Order(ImmutableArray<Guid> ids)
    { var chosen = ids.ToHashSet(); return included.Where(chosen.Contains).ToImmutableArray(); }
    private void Refresh()
    {
        SelectedPages = multipleMode ? multiple : ParseRange();
        Status = multipleMode && !multipleValid ? "Исправьте список страниц." : SelectedPages.IsEmpty ? "Выберите страницы." : SelectedPages.Length == PageCount ?
            "Для сохранения части выберите не все страницы." : "";
        PropertyChanged?.Invoke(this, new(null));
    }
    private ImmutableArray<Guid> ParseRange()
    {
        if (!int.TryParse(from, NumberStyles.None, CultureInfo.InvariantCulture, out int first) ||
            !int.TryParse(to, NumberStyles.None, CultureInfo.InvariantCulture, out int last) ||
            first < 1 || last < first || last > included.Length) return [];
        return included.Slice(first - 1, last - first + 1);
    }
}
