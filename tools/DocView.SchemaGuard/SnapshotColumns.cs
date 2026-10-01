using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DocView.SchemaGuard;

/// <summary>Offline extraction of column names from original CREATE TABLE exports; never used during a normal build.</summary>
public static class SnapshotColumns
{
    /// <summary>Parses table batches only, avoiding unrelated unimportable CLR definitions in the approved partial export.</summary>
    public static IReadOnlyList<TableColumnSet> Read(string database, string sql)
    {
        var parser = new TSql160Parser(true);
        using var input = new StringReader(sql);
        var tokens = parser.GetTokenStream(input, out var errors);
        if (errors.Count != 0) throw new InvalidDataException("Invalid snapshot tokens.");
        var result = new List<TableColumnSet>();
        var batch = new List<TSqlParserToken>();
        void Flush()
        {
            if (batch.Count >= 2 && batch[0].Text.Equals("CREATE", StringComparison.OrdinalIgnoreCase) &&
                batch[1].Text.Equals("TABLE", StringComparison.OrdinalIgnoreCase))
            {
                using var text = new StringReader(sql[batch[0].Offset..(batch[^1].Offset + batch[^1].Text.Length)]);
                var tree = (TSqlScript)parser.Parse(text, out var parseErrors);
                if (parseErrors.Count != 0) throw new InvalidDataException("Invalid table snapshot.");
                var table = (CreateTableStatement)tree.Batches.Single().Statements.Single();
                result.Add(new(database, table.SchemaObjectName.SchemaIdentifier?.Value ?? "dbo", table.SchemaObjectName.BaseIdentifier.Value,
                    table.Definition.ColumnDefinitions.Select(c => c.ColumnIdentifier.Value).ToArray()));
            }
            batch.Clear();
        }
        foreach (var token in tokens)
            if (token.TokenType is TSqlTokenType.Go or TSqlTokenType.EndOfFile) Flush();
            else if (token.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)) batch.Add(token);
        Flush();
        if (result.Count == 0) throw new InvalidDataException("No tables in snapshot.");
        return result;
    }
}
