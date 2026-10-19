using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Формирует условия одного сообщения через существующие разрешённые представления, совместимые с SQL 2008 R2.</summary>
/// <remarks>Called only by SqlFoundSearchStore inside its found-set write transaction. Owns SQL/parameters,
/// never connections or readers. Lists use one XML parameter each; original message text is never logged.</remarks>
internal static class MessageSearchSql
{
    /// <summary>Строит один связанный EXISTS; оба фильтра участников относятся к его единственному псевдониму сообщения.</summary>
    internal static string Compile(MessageSearchCriterion criterion, string key, Dictionary<string, object?> parameters)
    {
        string view = criterion.Scope switch { MessageSearchScope.Incoming => "vwСообщенияВходящие",
            MessageSearchScope.Outgoing => "vwСообщенияИсходящие", _ => "vwСообщения" };
        var conditions = new List<string> { "message.КодДокумента=d.КодДокумента" };
        void People(IReadOnlyList<int> ids, string suffix, string column)
        {
            if (ids.Count == 0) return;
            parameters[key + suffix] = new XElement("ids", ids.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
            conditions.Add($"message.{column} IN (SELECT p.n.value('.','int') FROM (SELECT CONVERT(xml,@{key}{suffix}) AS ids) a CROSS APPLY a.ids.nodes('/ids/id') p(n))");
        }
        People(criterion.Senders, "Senders", "КодСотрудникаОтправителя");
        People(criterion.Recipients, "Recipients", "КодСотрудникаПолучателя");
        if (criterion.Date is { } date)
        {
            if (date.Missing) conditions.Add("message.Отправлено IS NULL");
            if (date.From is { } from) { parameters[key + "From"] = from; conditions.Add($"message.Отправлено>=@{key}From"); }
            if (date.Until is { } until) { parameters[key + "Until"] = until; conditions.Add($"message.Отправлено<@{key}Until"); }
        }
        if (criterion.Text.Length > 0)
        {
            string escaped = criterion.Text.Replace("~", "~~").Replace("%", "~%").Replace("_", "~_").Replace("[", "~[").Replace("]", "~]");
            string pattern = (criterion.ContainsText ? "%" : "") + escaped + "%";
            bool longPattern = pattern.Length > 4000;
            parameters[key + "Text"] = longPattern ? criterion.Text : pattern;
            conditions.Add(longPattern ? $"CHARINDEX(@{key}Text,message.Сообщение){(criterion.ContainsText ? ">0" : "=1")}" : $"message.Сообщение LIKE @{key}Text ESCAPE N'~'");
        }
        if (criterion.Read) conditions.Add("message.Прочитано IS NOT NULL");
        if (criterion.Unread) conditions.Add("message.Прочитано IS NULL");
        void Hierarchy(int? excluded, string suffix, string hierarchy)
        {
            if (excluded is null) return;
            parameters[key + suffix] = excluded.Value;
            conditions.Add($"message.КодСотрудникаОтправителя IN (SELECT КодСотрудника FROM Инвентаризация.dbo.{hierarchy} WHERE КодСотрудника<>@{key}{suffix})");
        }
        Hierarchy(criterion.ManagersExcluding, "Manager", "vwРуководители");
        Hierarchy(criterion.SubordinatesExcluding, "Subordinate", "vwПодчинённые");
        return $"EXISTS(SELECT 1 FROM dbo.{view} message WHERE {string.Join(" AND ", conditions)})";
    }
}
