using System.Collections.Immutable;
using System.Text;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные упорядоченные записи представления DocumentDALC.SetDocPersons, общие для свойств и завершения сохранения.</summary>
/// <remarks>Only document/person columns are inserted; position/audit/rights/replication remain server-owned.
/// This is an autocommit batch, not an atomic action. The caller must preflight rights and reconcile partial
/// effects. Empty selection preserves the original unguarded delete branch and must be admitted separately.</remarks>
internal static class DocumentPersonSql
{
    /// <summary>Строит параметризованный исходный DELETE, затем отдельные IF NOT EXISTS(NOLOCK) INSERT.</summary>
    internal static (string Sql, Dictionary<string, object?> Values) Build(int documentId, ImmutableArray<int> selected)
    {
        if (documentId <= 0 || selected.IsDefault || selected.Length > 1024 || selected.Any(id => id <= 0) ||
            selected.Distinct().Count() != selected.Length) throw new ArgumentException("Invalid original person command.");
        var values = new Dictionary<string, object?> { ["DocID"] = documentId };
        var names = new string[selected.Length];
        for (int index = 0; index < selected.Length; index++)
        { names[index] = "@Person" + index; values[names[index][1..]] = selected[index]; }
        var sql = new StringBuilder("""
            DELETE
            FROM vwЛицаДокументов
            WHERE КодДокумента = @DocID
            AND Положение = 0
            """);
        if (!selected.IsEmpty)
            sql.Append(" AND КодЛица NOT IN (").AppendJoin(',', names).Append("""
                ) AND NOT EXISTS(SELECT * FROM ПодписиДокументов
                  WHERE ПодписиДокументов.КодДокумента=vwЛицаДокументов.КодДокумента
                    AND ПодписиДокументов.Дата=vwЛицаДокументов.Изменено)
                """);
        sql.Append(';');
        foreach (string name in names)
            sql.Append("""
                IF NOT EXISTS (
                    SELECT *
                    FROM vwЛицаДокументов (NOLOCK)
                    WHERE КодДокумента = @DocID
                    AND КодЛица =
                """)
                .Append(name).Append(") INSERT INTO vwЛицаДокументов(КодДокумента,КодЛица) VALUES(@DocID,")
                .Append(name).Append(");");
        // Observation after all original statements; it grants no transaction/rollback guarantee.
        sql.Append("SELECT 1 AS Responded;"); return (sql.ToString(), values);
    }
}
