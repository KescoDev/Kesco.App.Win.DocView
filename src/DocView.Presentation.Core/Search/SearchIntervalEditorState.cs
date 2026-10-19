using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Исходный выбор переключателя NumericIntervalSearchForm/DateIntervalSearchForm.</summary>
public enum SearchIntervalMode
{
    /// <summary>Обе включительные границы используют одно значение.</summary>
    Equal,
    /// <summary>Присутствует только включительная верхняя граница.</summary>
    AtMost,
    /// <summary>Присутствует только включительная нижняя граница.</summary>
    AtLeast,
    /// <summary>Присутствуют обе независимо редактируемые включительные границы.</summary>
    Range,
    /// <summary>Исходная настройка явно разрешает отсутствие границ.</summary>
    Missing
}

/// <summary>Отдельный черновик редактора интервала, независимый от элементов дат WPF и изменения XML.</summary>
/// <remarks>Used by source-shaped owned condition dialogs. Opening infers the source radio mode but never writes
/// XML. Cancel discards this object. Today resolves once for visible calendar fields while its selected symbolic
/// checkbox remains Today on OK. Search evaluation retains its own captured day. Raw malformed input is retained
/// for correction, never guessed as another date. Numeric commas follow source FillElement normalization only.</remarks>
public sealed class SearchIntervalEditorState
{
    /// <summary>Указывает календарное условие вместо числового интервала.</summary>
    public bool IsDate { get; }
    /// <summary>Исходная возможность HasEmpty: только подусловия даты документа и даты рассылки.</summary>
    public bool AllowsMissing { get; }
    /// <summary>Выбранное исходное сравнение, меняемое только явным взаимодействием с редактором.</summary>
    public SearchIntervalMode Mode { get; set; }
    /// <summary>Значение равенства, независимое от остальных исходных текстовых полей и дат.</summary>
    public string Equal { get; set; }
    /// <summary>Включительная верхняя граница режима AtMost.</summary>
    public string AtMost { get; set; }
    /// <summary>Включительная нижняя граница режима AtLeast.</summary>
    public string AtLeast { get; set; }
    /// <summary>Включительная нижняя граница диапазона.</summary>
    public string Minimum { get; set; }
    /// <summary>Включительная верхняя граница диапазона.</summary>
    public string Maximum { get; set; }
    /// <summary>Флажок сегодняшней даты для Equal; игнорируется в других режимах.</summary>
    public bool EqualToday { get; set; }
    /// <summary>Флажок сегодняшней даты для AtMost; игнорируется в других режимах.</summary>
    public bool AtMostToday { get; set; }
    /// <summary>Флажок сегодняшней даты для AtLeast; игнорируется в других режимах.</summary>
    public bool AtLeastToday { get; set; }

    /// <summary>Фиксирует исходные значения XML и переданную вызывающим кодом локальную дату; не зависит от системных часов или интерфейса.</summary>
    public SearchIntervalEditorState(SearchEditorOption option, DateTime today)
    {
        var source = SearchSourceCatalog.Find(option.Name);
        if (source?.LegacyEditor is not ("NumericIntervalSearchForm" or "DateIntervalSearchForm"))
            throw new ArgumentException("This condition has no source interval editor.", nameof(option));
        IsDate = source.LegacyEditor == "DateIntervalSearchForm";
        AllowsMissing = IsDate && option.Name is "Дата" or "Image.SpreadOutWhen" or "Image.NotSpreadOutWhen";
        string min = option.Attributes.GetValueOrDefault("min") ?? "", max = option.Attributes.GetValueOrDefault("max") ?? "";
        Mode = min.Length == 0 && max.Length == 0 ? AllowsMissing ? SearchIntervalMode.Missing : SearchIntervalMode.Equal :
            min.Length == 0 ? SearchIntervalMode.AtMost : max.Length == 0 ? SearchIntervalMode.AtLeast :
            min == max ? SearchIntervalMode.Equal : SearchIntervalMode.Range;
        string Visible(string value) => IsDate && (value.Length == 0 || value == "Today") ? today.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : value;
        Equal = AtLeast = Minimum = Visible(min); AtMost = Maximum = Visible(max);
        EqualToday = IsDate && min == "Today" && max == "Today" && Mode == SearchIntervalMode.Equal;
        AtMostToday = IsDate && max == "Today" && Mode == SearchIntervalMode.AtMost;
        AtLeastToday = IsDate && min == "Today" && Mode == SearchIntervalMode.AtLeast;
    }

    /// <summary>При подтверждении создаёт изменение двух полей; пустые значения удаляют соответствующую границу через порт редактора.</summary>
    /// <remarks>Search-specific units, range ordering and SQL date limits remain in the existing analyzer/Domain
    /// contracts. This method owns only source editor formatting, radio selection and symbolic Today mapping.</remarks>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        if (!Enum.IsDefined(Mode) || Mode == SearchIntervalMode.Missing && !AllowsMissing)
            throw new ArgumentException("Режим интервала недоступен для этого условия.");
        string Value(string value, bool symbolic = false)
        {
            if (!IsDate) return value.Replace(',', '.').Trim();
            if (symbolic) return "Today";
            if (!DateTime.TryParseExact(value, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ArgumentException("Укажите существующую дату в формате дд.ММ.гггг.");
            return date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        }
        (string min, string max) = Mode switch
        {
            SearchIntervalMode.Equal => (Value(Equal, EqualToday), Value(Equal, EqualToday)),
            SearchIntervalMode.AtMost => ("", Value(AtMost, AtMostToday)),
            SearchIntervalMode.AtLeast => (Value(AtLeast, AtLeastToday), ""),
            SearchIntervalMode.Range => (Value(Minimum), Value(Maximum)),
            _ => ("", "")
        };
        return new Dictionary<string, string> { ["min"] = min, ["max"] = max };
    }
}
