using Microsoft.Data.SqlClient;

namespace DocView.SchemaGuard;

/// <summary>Original table identity and its ordered column names; excludes types, expressions and other DDL.</summary>
public sealed record TableColumnSet(string Database, string Schema, string Table, IReadOnlyList<string> Columns);

/// <summary>Lightweight build gate for table/column composition only, as requested by the user.</summary>
/// <remarks>Stand-only tool. Owns one Windows-authenticated localhost connection and reader, with 2/3 second
/// connect/command limits and no retries. Executes one metadata query for all three databases; reads no table data.
/// Full definition verification is disabled. Never creates or accepts a baseline from live metadata.</remarks>
public static class TableColumns
{
    /// <summary>Reads user-table columns in stable logical order, independent of object IDs and physical column-ID gaps.</summary>
    public static IReadOnlyList<TableColumnSet> Read()
    {
        using var connection = new SqlConnection("Server=localhost;Database=master;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=2;ConnectRetryCount=0;Application Name=DocView.SchemaGuard");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandTimeout = 3;
        // Names are fixed tool configuration, not user input. Fail closed if catalog visibility is incomplete.
        string[] databases = ["Документы", "Справочники", "Инвентаризация"];
        command.CommandText = string.Join("\n", databases.Select(db =>
            $"USE [{db}]; IF ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION'),0) <> 1 RAISERROR('Metadata visibility required',16,1);")) +
            "\n" + string.Join(" UNION ALL ", databases.Select(db => $$"""
                SELECT
                    N'{{db}}' AS DatabaseName,
                    s.name AS SchemaName,
                    t.name AS TableName,
                    c.name AS ColumnName,
                    c.column_id AS Ordinal

                FROM [{{db}}].sys.tables t

                JOIN [{{db}}].sys.schemas s
                  ON s.schema_id = t.schema_id

                JOIN [{{db}}].sys.columns c
                  ON c.object_id = t.object_id

                WHERE t.is_ms_shipped = 0
                """)) + " ORDER BY DatabaseName,SchemaName,TableName,Ordinal;";
        using var reader = command.ExecuteReader();
        var rows = new List<(string Database, string Schema, string Table, string Column)>();
        while (reader.Read()) rows.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        return rows.GroupBy(r => (r.Database, r.Schema, r.Table))
            .Select(g => new TableColumnSet(g.Key.Database, g.Key.Schema, g.Key.Table, g.Select(r => r.Column).ToArray())).ToArray();
    }

    /// <summary>Detects added/removed/renamed tables or columns and changed column order without comparing other schema metadata.</summary>
    public static IReadOnlyList<string> Compare(IReadOnlyList<TableColumnSet> expected, IReadOnlyList<TableColumnSet> actual)
    {
        if (expected.Count == 0 || expected.Any(t => t.Columns.Count == 0)) throw new InvalidDataException("Empty column baseline.");
        var left = expected.ToDictionary(t => (t.Database, t.Schema, t.Table));
        var right = actual.ToDictionary(t => (t.Database, t.Schema, t.Table));
        return left.Keys.Union(right.Keys).Where(key => !left.TryGetValue(key, out var before) ||
            !right.TryGetValue(key, out var after) || !before.Columns.SequenceEqual(after.Columns, StringComparer.Ordinal))
            .Select(key => $"{key.Database}.{key.Schema}.{key.Table}").ToArray();
    }
}
