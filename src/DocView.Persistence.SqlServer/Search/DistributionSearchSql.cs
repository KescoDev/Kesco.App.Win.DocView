using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Построение условий распространения изображений SQL 2008 R2, общее для положительного и отрицательного поиска.</summary>
/// <remarks>Called only by SqlFoundSearchStore. Produces owned SQL and parameter values, never executes queries.
/// Metadata stays in SQL. Every-employee uses relational division rather than one SQL fragment per employee.
/// DIV-011 preserves destination text; LIKE metacharacters are escaped only in the parameter copy.</remarks>
internal static class DistributionSearchSql
{
    /// <summary>Добавляет ограниченные параметры и объявления в набор поиска найденного и возвращает связанное условие.</summary>
    internal static string Compile(ImageDistributionCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters)
    {
        if (criterion.Employees.Count > 0)
        {
            parameters[key + "Who"] = new XElement("ids", criterion.Employees.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
            declarations.Add($$"""
                DECLARE @{{key}}People xml = CONVERT (xml, @{{key}}Who);
                """);
        }
        if (criterion.From is { } from) parameters[key + "From"] = from;
        if (criterion.Until is { } until) parameters[key + "Until"] = until;
        bool literalPosition = false;
        if (criterion.Destination.Length > 0)
        {
            string escaped = criterion.Destination.Replace("~", "~~").Replace("%", "~%").Replace("_", "~_").Replace("[", "~[");
            string pattern = (criterion.ContainsText ? "%" : "") + escaped + "%";
            // SQL LIKE допускает только 8000 байтов шаблона. Сохраняем длинный буквальный текст через CHARINDEX
            // вместо усечения или отклонения допустимого значения Domain длиной <=4000 символов.
            literalPosition = pattern.Length > 4000;
            parameters[key + "Where"] = literalPosition ? criterion.Destination : pattern;
        }
        var channels = new List<string>();
        void Channel(ImageDistributionChannel flag, string source, string employee, string date, string destination, string extra = "")
        {
            if (!criterion.Channels.HasFlag(flag)) return;
            string filter = "e.КодИзображенияДокумента=img.КодИзображенияДокумента" + extra;
            if (criterion.From.HasValue) filter += $" AND e.{date}>=@{key}From";
            if (criterion.Until.HasValue) filter += $" AND e.{date}<@{key}Until";
            if (criterion.Destination.Length > 0)
                filter += literalPosition
                    ? $" AND CHARINDEX(@{key}Where,e.{destination}){(criterion.ContainsText ? ">0" : "=1")}"
                    : $" AND e.{destination} LIKE @{key}Where ESCAPE N'~'";
            if (criterion.Employees.Count == 0) channels.Add($"EXISTS(SELECT 1 FROM {source} e WHERE {filter})");
            else if (criterion.EveryEmployee)
                channels.Add($"NOT EXISTS(SELECT 1 FROM @{key}People.nodes('/ids/id') p(n) WHERE NOT EXISTS(SELECT 1 FROM {source} e WHERE {filter} AND e.{employee}=p.n.value('.','int')))");
            else
                channels.Add($"EXISTS(SELECT 1 FROM {source} e WHERE {filter} AND e.{employee} IN(SELECT p.n.value('.','int') FROM @{key}People.nodes('/ids/id') p(n)))");
        }
        Channel(ImageDistributionChannel.Email, "dbo.logEmail", "КодСотрудника", "ВремяОтправки", "EmailПолучателя");
        Channel(ImageDistributionChannel.Download, "dbo.logSaveDisk", "КодСотрудника", "ВремяСохранения", "Путь");
        Channel(ImageDistributionChannel.Print, "dbo.logPrint", "КодСотрудника", "ВремяПечати", "Принтер");
        Channel(ImageDistributionChannel.Fax, "dbo.vwИзображенияДокументовlog", "КодСотрудника", "ВремяОтправки", "АдресПолучателя",
            " AND e.Direction=2 AND e.ТипОтправления=1");
        return $"{(criterion.Negated ? "NOT " : "")}EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов img WHERE img.КодДокумента=d.КодДокумента AND ({string.Join(" OR ", channels.Select(x => "(" + x + ")"))}))";
    }
}
