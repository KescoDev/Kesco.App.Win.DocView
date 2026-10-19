using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Формирует наличие печатных форм по разрешённым изображениям и представлению каталога языка оператора.</summary>
/// <remarks>DataAccess executes this SQL2008R2 expression in the found transaction. DIV-020 combines individual
/// absence predicates; it never requires one catalog name to equal several different names. No image/file loading,
/// SQL concatenation of user values, alphabet normalization or replacement of OR inside names.</remarks>
internal static class PrintedFormSearchSql
{
    /// <summary>Строит сгруппированное условие AND/OR; пустой список сохраняет прежнюю проверку положительного идентификатора.</summary>
    internal static string Compile(PrintedFormCriterion criterion, string key, Dictionary<string, object?> parameters)
    {
        string Exists(string condition) => $"{(criterion.Exists ? "" : "NOT ")}EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов image WHERE image.КодДокумента=d.КодДокумента AND {condition})";
        if (criterion.Names.Count == 0) return Exists("image.КодПечатнойФормы>0");
        var terms = new List<string>();
        for (int i = 0; i < criterion.Names.Count; i++)
        {
            string name = key + "Form" + i;
            parameters[name] = criterion.Names[i];
            terms.Add(Exists($"EXISTS(SELECT 1 FROM dbo.vwПечатныеФормы form WHERE form.КодПечатнойФормы=image.КодПечатнойФормы AND RTRIM(form.ПечатнаяФорма)=@{name})"));
        }
        return "(" + string.Join(criterion.RequireAll ? " AND " : " OR ", terms) + ")";
    }
}
