using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Построение поиска подписей и штампов SQL 2008 R2 с сохранением прежних исходных подписей разрешённого документа-кандидата.</summary>
/// <remarks>Used only inside SqlFoundSearchStore's transaction. No signature bodies/resources are materialized.
/// Authorized forms/images are used where required by the original contract. No schema or signature changes.</remarks>
internal static class SignatureSearchSql
{
    /// <summary>Формирует полное условие с ограниченными XML-параметрами идентификаторов и правильно сгруппированными отрицаниями.</summary>
    internal static string Compile(SignatureSearchCriterion criterion, string key, Dictionary<string, object?> parameters)
    {
        string body;
        if (criterion.Kind == SignatureSearchKind.UnrestrictedImage)
            body = "EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов image WHERE image.КодДокумента=d.КодДокумента AND NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов mark WHERE mark.КодДокумента=d.КодДокумента AND mark.ТипПодписи=101 AND mark.КодИзображенияДокумента=image.КодИзображенияДокумента))";
        else if (criterion.Kind == SignatureSearchKind.NotAnnulled)
        {
            body = "NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов signature WHERE signature.КодДокумента=d.КодДокумента AND signature.ТипПодписи=2)";
            if (criterion.IncludeFormCompletion) body += " OR (EXISTS(SELECT 1 FROM dbo.vwДокументыДанные form WHERE form.КодДокумента=d.КодДокумента) AND NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов signature WHERE signature.КодДокумента=d.КодДокумента AND signature.ТипПодписи=1 AND signature.КодИзображенияДокумента IS NULL))";
        }
        else
        {
            var filters = new List<string> { "signature.КодДокумента=d.КодДокумента" };
            if (criterion.Kind == SignatureSearchKind.Annulment)
                filters.Add(criterion.IncludeFormCompletion
                    ? "((signature.ТипПодписи=2 AND signature.КодИзображенияДокумента IS NOT NULL) OR (signature.ТипПодписи=1 AND signature.КодИзображенияДокумента IS NULL))"
                    : "signature.ТипПодписи=2 AND signature.КодИзображенияДокумента IS NOT NULL");
            else
            {
                if (criterion.Scope == SignatureSearchScope.Image) filters.Add("signature.КодИзображенияДокумента IS NOT NULL");
                if (criterion.Scope == SignatureSearchScope.Document) filters.Add("signature.КодИзображенияДокумента IS NULL");
                string? type = criterion.Kind switch { SignatureSearchKind.ExceptRestriction => "signature.ТипПодписи<>101",
                    SignatureSearchKind.Completion => "signature.ТипПодписи=1 AND signature.КодИзображенияДокумента IS NULL",
                    SignatureSearchKind.Stamp => "signature.ТипПодписи=100", SignatureSearchKind.Restriction => "signature.ТипПодписи=101", _ => null };
                if (type is not null) filters.Add(type);
            }
            if (criterion.Date is { } date)
            {
                if (date.Missing) filters.Add("signature.Дата IS NULL");
                if (date.From is { } from) { parameters[key + "From"] = from; filters.Add($"signature.Дата>=@{key}From"); }
                if (date.Until is { } until) { parameters[key + "Until"] = until; filters.Add($"signature.Дата<@{key}Until"); }
            }
            string source = """
                SELECT 1
                FROM dbo.ПодписиДокументов signature
                WHERE 
                """ + string.Join(" AND ", filters);
            body = "EXISTS(" + source + ")";
            if (criterion.Ids.Count > 0)
            {
                parameters[key + "Ids"] = new XElement("ids", criterion.Ids.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
                string list = $$"""
                    SELECT 1
                    FROM (
                        SELECT CONVERT (xml, @{{key}}Ids) AS ids) a CROSS APPLY a.ids.nodes ('/ids/id') p (n)
                    """;
                string identity = "p.n.value('.','int')";
                string match = criterion.Kind == SignatureSearchKind.Stamp ? $"signature.КодШтампа={identity}" : criterion.Kind == SignatureSearchKind.Restriction
                    ? $"signature.КодСотрудника={identity}" : $"(signature.КодСотрудника={identity} OR signature.КодСотрудникаЗА={identity})";
                if (criterion.RequireAll && criterion.OneSignature)
                {
                    // Явные сравнения допускающих null значений приводят реляционное деление к тем же правилам истинности, что и AND.
                    string nonMatch = criterion.Kind == SignatureSearchKind.Stamp ? $"(signature.КодШтампа IS NULL OR signature.КодШтампа<>{identity})"
                        : criterion.Kind == SignatureSearchKind.Restriction ? $"(signature.КодСотрудника IS NULL OR signature.КодСотрудника<>{identity})"
                        : $"((signature.КодСотрудника IS NULL OR signature.КодСотрудника<>{identity}) AND (signature.КодСотрудникаЗА IS NULL OR signature.КодСотрудникаЗА<>{identity}))";
                    body = $"EXISTS({source} AND NOT EXISTS({list} WHERE {nonMatch}))";
                }
                else if (criterion.RequireAll)
                    body = $"NOT EXISTS({list} WHERE NOT EXISTS({source} AND {match}))";
                else body = $"EXISTS({source} AND EXISTS({list} WHERE {match}))";
            }
            if (!criterion.Exists) body = "NOT (" + body + ")";
        }
        return (criterion.RequireMainImage ? "(d.КодИзображенияДокументаОсновного IS NOT NULL AND (" : "(") + body + (criterion.RequireMainImage ? "))" : ")");
    }
}
