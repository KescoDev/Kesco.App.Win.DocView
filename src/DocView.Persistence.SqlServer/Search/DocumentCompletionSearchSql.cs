using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Формирует прежние условия завершения по разрешённым представлениям содержимого; операции БД не выполняет.</summary>
/// <remarks>SQL2008R2 XML/table variables bound employee lists without thousands of scalar parameters.
/// DIV-015 quantifies the complete per-author predicate. Signature authors retain legacy КодСотрудника semantics.
/// Missing physical content/form diagnostics remain separate in SqlFoundSearchStore; no records are excluded here.</remarks>
internal static class DocumentCompletionSearchSql
{
    /// <summary>Возвращает сгруппированное условие и регистрирует ограниченные данные сотрудников для транзакции SqlFoundSearchStore.</summary>
    internal static string Compile(DocumentCompletionCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters)
    {
        const string form = "EXISTS(SELECT 1 FROM dbo.vwДокументыДанные e WHERE e.КодДокумента=d.КодДокумента)";
        string Signature(string author) => $"EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=d.КодДокумента AND s.ТипПодписи=1 AND s.КодИзображенияДокумента IS NULL {author})";
        string Unannulled(string author) => $"""
            EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов i WHERE i.КодДокумента=d.КодДокумента
                AND NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодИзображенияДокумента=i.КодИзображенияДокумента AND s.ТипПодписи=2 {author}))
            """;
        string Completed(string author) => $"({Signature(author)} OR (NOT {form} AND NOT {Unannulled(author)}))";
        if (!criterion.Completed) return $"(({form} AND NOT {Signature("")}) OR (NOT {form} AND {Unannulled("")}))";
        if (criterion.Employees.Count == 0) return Completed("");
        parameters[key] = new XElement("ids", criterion.Employees.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
        declarations.Add($$"""
            DECLARE @{{key}}Xml xml = CONVERT (xml, @{{key}});
            DECLARE @{{key}}Employees TABLE (Id int PRIMARY KEY);
            INSERT @{{key}}Employees
            SELECT x.n.value ('.', 'int')
            FROM @{{key}}Xml.nodes ('/ids/id') x (n);
            """);
        string match = Completed("AND s.КодСотрудника=actor.Id");
        return criterion.EveryEmployee ? $"NOT EXISTS(SELECT 1 FROM @{key}Employees actor WHERE NOT {match})"
            : $"EXISTS(SELECT 1 FROM @{key}Employees actor WHERE {match})";
    }
}
