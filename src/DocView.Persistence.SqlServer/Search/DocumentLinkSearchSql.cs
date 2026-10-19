using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Использует существующие разрешённые связи, документы и прежние функции перехода по связям без изменения схемы.</summary>
/// <remarks>Called only by SqlFoundSearchStore; parameters and temporary type sets share its atomic transaction.
/// SQL2008R2 functions fn_ВсеОснования/fn_ВсеВытекающие remain database-owned dependencies.</remarks>
internal static class DocumentLinkSearchSql
{
    /// <summary>Создаёт условие с постоянными идентификаторами; необязательные объединения типов следуют согласованным правилам.</summary>
    internal static string Compile(DocumentCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters)
    {
        if (criterion is DocumentRelationCriterion relation)
        {
            parameters[key] = relation.DocumentId;
            var terms = new List<string>();
            if (relation.Bases) terms.Add(relation.AllBases
                ? $"EXISTS(SELECT 1 FROM dbo.fn_ВсеОснования(@{key}) related WHERE related.КодДокумента=d.КодДокумента)"
                : $"EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов related WHERE related.КодДокументаВытекающего=@{key} AND related.КодДокументаОснования=d.КодДокумента)");
            if (relation.Results) terms.Add(relation.AllResults
                ? $"EXISTS(SELECT 1 FROM dbo.fn_ВсеВытекающие(@{key}) related WHERE related.КодДокумента=d.КодДокумента)"
                : $"EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов related WHERE related.КодДокументаОснования=@{key} AND related.КодДокументаВытекающего=d.КодДокумента)");
            return "(" + string.Join(" OR ", terms) + ")";
        }
        if (criterion is not LinkedDocumentTypeCriterion type) throw new ArgumentException("Unsupported link criterion.", nameof(criterion));
        string linked = type.Basis ? "КодДокументаОснования" : "КодДокументаВытекающего";
        string owner = type.Basis ? "КодДокументаВытекающего" : "КодДокументаОснования";
        string typeFilter = type.Types is null ? "" : " AND " + DocumentTypeSearchSql.Compile(type.Types, key, declarations, parameters, "linked.КодТипаДокумента");
        return $"{(type.Exists ? "" : "NOT ")}EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов relation JOIN dbo.vwДокументы linked ON linked.КодДокумента=relation.{linked} WHERE relation.{owner}=d.КодДокумента{typeFilter})";
    }
}
