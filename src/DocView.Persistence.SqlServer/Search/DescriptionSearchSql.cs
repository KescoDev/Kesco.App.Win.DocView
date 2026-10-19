using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Формирует ограниченный список описаний внутри транзакции найденного без загрузки описаний в интерфейс.</summary>
/// <remarks>DataAccess executes the SQL2008R2 predicate. Each literal is parameterized and escaped once;
/// neither source whitespace nor the description alphabet is normalized. Grouping preserves surrounding AND criteria.</remarks>
internal static class DescriptionSearchSql
{
    /// <summary>Возвращает сгруппированное выражение вхождения с выбранным правилом «каждый» или «любой».</summary>
    internal static string Compile(DocumentDescriptionCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters)
    {
        var predicates = new List<string>();
        for (int i = 0; i < criterion.Terms.Count; i++)
        {
            string name = key + "Description" + i;
            parameters[name] = criterion.Terms[i];
            predicates.Add(DocumentTextSearchSql.Match("d.Описание", "@" + name, name, DocumentTextPosition.Contains, criterion.Terms[i], declarations));
        }
        return "(" + string.Join(criterion.RequireAll ? " AND " : " OR ", predicates) + ")";
    }
}
