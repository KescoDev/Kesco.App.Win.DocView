using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Определяет выбранные типы на сервере внутри атомарной транзакции найденного.</summary>
/// <remarks>Preserves legacy S relationships and inclusive L/R descendant ranges. DIV-018 unions every selector;
/// DIV-019 missing roots contribute no IDs. A single XML parameter supports SQL2008R2 without scalar-ID limits.
/// Catalog IDs remain server-side, and the final document view still enforces authorization. No catalog writes.</remarks>
internal static class DocumentTypeSearchSql
{
    /// <summary>Регистрирует ограниченный XML-параметр выбора и однократно создаёт различные совпавшие идентификаторы типов.</summary>
    /// <remarks>documentTypeColumn is a fixed provider-owned alias/column supplied by the document or linked-document
    /// compiler, never UI/XML input. It allows DIV-025 to reuse the same catalog union without querying it twice.</remarks>
    internal static string Compile(DocumentTypeCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters,
        string documentTypeColumn = "d.КодТипаДокумента")
    {
        parameters[key + "Types"] = new XElement("types", criterion.Selections.Select(s => new XElement("type",
            new XAttribute("id", s.TypeId), new XAttribute("s", s.Similar ? 1 : 0), new XAttribute("c", s.Descendants ? 1 : 0)))).ToString(SaveOptions.DisableFormatting);
        declarations.Add($$"""
            DECLARE @{{key}}TypeXml xml = CONVERT (xml, @{{key}}Types);
            DECLARE @{{key}}TypeIds TABLE (Id int PRIMARY KEY);
            INSERT @{{key}}TypeIds
            SELECT DISTINCT result.КодТипаДокумента
            FROM @{{key}}TypeXml.nodes ('/types/type') x (n) CROSS APPLY (
                SELECT x.n.value ('@id', 'int') AS Id, x.n.value ('@s', 'bit') AS Similar, x.n.value ('@c', 'bit') AS Children) choice
            JOIN dbo.ТипыДокументов seed ON seed.КодТипаДокумента = choice.Id CROSS APPLY (
                SELECT CASE WHEN seed.ТипДокумента IS NULL THEN seed.КодТипаДокумента
                ELSE seed.Parent
                END AS SimilarParent) family
            JOIN dbo.ТипыДокументов root ON (choice.Similar = 0
                AND root.КодТипаДокумента = seed.КодТипаДокумента)
            OR (choice.Similar = 1
                AND ((family.SimilarParent IS NULL
                        AND root.КодТипаДокумента = seed.КодТипаДокумента)
                    OR root.Parent = family.SimilarParent))
            JOIN dbo.ТипыДокументов result ON (choice.Children = 0
                AND result.КодТипаДокумента = root.КодТипаДокумента)
            OR (choice.Children = 1
                AND root.L <= result.L
                AND result.R <= root.R);
            """);
        return $"EXISTS(SELECT 1 FROM @{key}TypeIds selected WHERE selected.Id={documentTypeColumn})";
    }
}
