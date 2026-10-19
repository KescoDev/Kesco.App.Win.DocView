using System.Globalization;

namespace DocView.Domain;

/// <summary>Свободный поиск, требующий понимания каталога поставщиком внутри транзакции найденного.</summary>
/// <remarks>The original input and lexical spans survive interpretation. Providers preserve legacy type/title
/// recognition before date/number classification, with approved DIV-016/017 lexical/date corrections.</remarks>
public sealed class FreeSearchCriterion(string value) : DocumentCriterion
{
    /// <summary>Проверенный неизменный ввод, а не SQL и не заранее раскрытый список совпавших идентификаторов документов.</summary>
    public FreeSearchInput Input { get; } = new(value);
}

/// <summary>Явное распознавание календарной даты свободного поиска независимо от текущей даты и культуры.</summary>
public static class FreeSearchDate
{
    /// <summary>Распознаёт только dd.MM.yyyy и yyyy-MM-dd; неверные и другие форматы остаются буквальными кандидатами номера.</summary>
    public static bool TryParse(string value, out DateTime date) => DateTime.TryParseExact(value,
        ["dd.MM.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
