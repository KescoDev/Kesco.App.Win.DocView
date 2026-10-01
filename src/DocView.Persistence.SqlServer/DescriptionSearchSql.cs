using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Compiles a bounded description list inside the found-set transaction without loading descriptions into UI.</summary>
/// <remarks>DataAccess executes the SQL2008R2 predicate. Each literal is parameterized and escaped once;
/// neither source whitespace nor the description alphabet is normalized. Grouping preserves surrounding AND criteria.</remarks>
internal static class DescriptionSearchSql
{
    /// <summary>Returns one grouped contains expression using the selected list quantifier.</summary>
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
