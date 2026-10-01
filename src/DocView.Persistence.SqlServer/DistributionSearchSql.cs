using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 predicate compiler for image distribution, shared by positive/negative searches (DIV-010).</summary>
/// <remarks>Called only by SqlFoundSearchStore. Produces owned SQL and parameter values, never executes queries.
/// Metadata stays in SQL. Every-employee uses relational division rather than one SQL fragment per employee.
/// Existing word-normalization functions run once per criterion inside the found-set transaction.</remarks>
internal static class DistributionSearchSql
{
    /// <summary>Appends bounded parameters/declarations to the owning found-search batch and returns its correlated predicate.</summary>
    internal static string Compile(ImageDistributionCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters)
    {
        if (criterion.Employees.Count > 0)
        {
            parameters[key + "Who"] = new XElement("ids", criterion.Employees.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
            declarations.Add($"DECLARE @{key}People xml=CONVERT(xml,@{key}Who);");
        }
        if (criterion.From is { } from) parameters[key + "From"] = from;
        if (criterion.Until is { } until) parameters[key + "Until"] = until;
        if (criterion.Destination.Length > 0)
        {
            parameters[key + "Where"] = criterion.Destination;
            declarations.Add($"DECLARE @{key}Pattern nvarchar(max)=LTRIM(RTRIM(Инвентаризация.dbo.fn_SplitWords(Инвентаризация.dbo.fn_ReplaceKeySymbols(@{key}Where))));");
            declarations.Add(criterion.ContainsText
                ? $"SET @{key}Pattern=N'%'+@{key}Pattern+N'%';"
                : $"SET @{key}Pattern=@{key}Pattern+N'%';");
        }
        var channels = new List<string>();
        void Channel(ImageDistributionChannel flag, string source, string employee, string date, string destination, string extra = "")
        {
            if (!criterion.Channels.HasFlag(flag)) return;
            string filter = "e.КодИзображенияДокумента=img.КодИзображенияДокумента" + extra;
            if (criterion.From.HasValue) filter += $" AND e.{date}>=@{key}From";
            if (criterion.Until.HasValue) filter += $" AND e.{date}<@{key}Until";
            if (criterion.Destination.Length > 0)
                filter += $" AND e.{destination} LIKE @{key}Pattern";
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
