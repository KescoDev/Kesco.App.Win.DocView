namespace DocView.Domain;

/// <summary>Прежняя нормализация поиска имени и логина сотрудника, общая для SQL и явного имитатора справочника.</summary>
/// <remarks>EmployeeParser accepts one to three name parts and replaces visually similar Cyrillic letters
/// for the database's RL columns. This is not transliteration. The picker searches one expression at a time.</remarks>
public sealed class EmployeeSearch
{
    /// <summary>Части имени после начального разбиения; удаление пунктуации для буквального ввода отключено.</summary>
    public IReadOnlyList<string> Words { get; }
    /// <summary>Части со зрительно равнозначными кириллическими и латинскими символами для сопоставления со столбцами имён RL.</summary>
    public IReadOnlyList<string> Folded { get; }
    /// <summary>Явный просмотр с пустым вводом разбивается на страницы поставщиком.</summary>
    public bool Browse { get; }
    /// <summary>Фиксирует ограниченное поисковое выражение; неподдерживаемое число частей не совпадает ни с одним сотрудником.</summary>
    /// <param name="preserveLiterals">B08 opt-in keeps punctuation in the search copy; existing mailing-list callers retain their contract.</param>
    /// <param name="query">One expression; the owning editor separates multiple employee expressions.</param>
    public EmployeeSearch(string query, bool preserveLiterals = false)
    {
        ArgumentNullException.ThrowIfNull(query);
        if(query.Length>200)throw new ArgumentException("Employee search too long.",nameof(query));
        Browse=string.IsNullOrWhiteSpace(query);
        const string removed="]\\*+?|{[()^$#%'";
        string cleaned=new(query.Where(c=>preserveLiterals||!removed.Contains(c)).Select(c=>c=='.'?' ':c).ToArray());
        Words=cleaned.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        Folded=Words.Select(Fold).ToArray();
    }
    /// <summary>Воспроизводит Replacer.ReplaceRusLat для заранее вычисленных полей RL справочника.</summary>
    public static string Fold(string text)
    {
        return new string(text.Select(c=>char.ToUpperInvariant(c) switch
        {'Ё'=>'e','К'=>'k','Е'=>'e','Н'=>'h','Х'=>'x','В'=>'b','А'=>'a','Р'=>'p','О'=>'o','С'=>'c','М'=>'m','Т'=>'t',_=>c}).ToArray());
    }
}
