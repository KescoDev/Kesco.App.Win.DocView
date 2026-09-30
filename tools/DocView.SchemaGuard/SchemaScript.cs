using System.Security.Cryptography;
using System.Text;
using System.Collections;
using System.Reflection;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DocView.SchemaGuard;

/// <summary>Canonical DDL batches, independent of formatting/comments/order but preserving literals and every schema token.</summary>
public sealed record SchemaBatch(int Line, string Hash, string Label, string Canonical);

/// <summary>Tokenizes scripts without executing them; GO inside a string/comment is never treated as a batch boundary.</summary>
public static class SchemaScript
{
    /// <summary>Returns schema batches with ANSI_NULLS/QUOTED_IDENTIFIER incorporated into module definitions.</summary>
    public static IReadOnlyList<SchemaBatch> Read(string sql)
    {
        var parser = new TSql170Parser(true);
        using var reader = new StringReader(sql);
        var tokens = parser.GetTokenStream(reader, out var errors);
        if (errors.Count != 0) throw new InvalidDataException("Snapshot contains lexical errors.");
        var batches = new List<SchemaBatch>();
        var pending = new List<TSqlParserToken>();
        string ansi = "ON", quoted = "ON", padding = "ON";
        void Flush()
        {
            if (pending.Count == 0) return;
            string[] words = pending.Select(CanonicalToken).ToArray();
            string prefix = string.Join(" ", words.Take(3));
            if (words[0] == "SET")
            {
                if (words[1] == "ANSI_NULLS") ansi = words[2];
                if (words[1] == "QUOTED_IDENTIFIER") quoted = words[2];
                if (words[1] == "ANSI_PADDING") padding = words[2];
            }
            else if (words[0] != "USE" && !prefix.StartsWith("ALTER DATABASE ", StringComparison.Ordinal)
                && !prefix.StartsWith("IF DB_ID (", StringComparison.Ordinal))
            {
                bool module = words[0] is "CREATE" or "ALTER" && words[1] is "PROCEDURE" or "PROC" or "FUNCTION" or "VIEW" or "TRIGGER";
                string canonical = string.Join("\u001f", words) + (module ? $"\u001eANSI_NULLS={ansi};QUOTED_IDENTIFIER={quoted}" : "");
                if (prefix.StartsWith("CREATE TABLE ", StringComparison.Ordinal) ||
                    prefix.StartsWith("ALTER TABLE ", StringComparison.Ordinal))
                {
                    int start = pending[0].Offset, end = pending[^1].Offset + pending[^1].Text.Length;
                    using var batchReader = new StringReader(sql[start..end]);
                    var tree = parser.Parse(batchReader, out var parseErrors);
                    if (parseErrors.Count != 0) throw new InvalidDataException("Cannot compare table definition.");
                    var builder = new StringBuilder(); AppendAst(builder, tree); canonical = builder.ToString();
                    if (prefix.StartsWith("CREATE TABLE ", StringComparison.Ordinal)) canonical += "\u001eANSI_PADDING=" + padding;
                }
                string label = string.Join(" ", pending.Take(7).Select(x => x.TokenType is TSqlTokenType.AsciiStringLiteral or TSqlTokenType.UnicodeStringLiteral
                    ? "<literal>" : CanonicalToken(x) is { Length: > 120 } ? "<long token>" : CanonicalToken(x)));
                batches.Add(new(pending[0].Line, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))), label, canonical));
            }
            pending.Clear();
        }
        foreach (var token in tokens)
        {
            if (token.TokenType is TSqlTokenType.Go or TSqlTokenType.EndOfFile) Flush();
            else if (token.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)) pending.Add(token);
        }
        Flush();
        return batches;
    }

    /// <summary>Ignores only redundant expression parentheses; the AST retains operator precedence and associativity.</summary>
    private static void AppendAst(StringBuilder result, object? value)
    {
        if (value is ParenthesisExpression scalar) { AppendAst(result, scalar.Expression); return; }
        if (value is BooleanParenthesisExpression boolean) { AppendAst(result, boolean.Expression); return; }
        if (value is null) { result.Append("null;"); return; }
        if (value is TSqlFragment fragment)
        {
            result.Append(fragment.GetType().Name).Append('{');
            foreach (var property in fragment.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                if (property.GetIndexParameters().Length != 0) continue;
                if (property.Name is "StartOffset" or "StartLine" or "StartColumn" or "FragmentLength" or "FirstTokenIndex" or "LastTokenIndex" or "ScriptTokenStream" or "QuoteType") continue;
                result.Append(property.Name).Append('=');
                object? child = property.GetValue(fragment);
                if (fragment is Identifier or NullLiteral && child is string identifier) child = identifier.ToUpperInvariant();
                AppendAst(result, child);
            }
            result.Append('}');
        }
        else if (value is string text) result.Append(text.Length).Append(':').Append(text).Append(';');
        else if (value is IEnumerable items) { result.Append('['); foreach (var item in items) AppendAst(result, item); result.Append(']'); }
        else result.Append(value).Append(';');
    }

    private static string CanonicalToken(TSqlParserToken token)
    {
        string value = token.Text;
        if (token.TokenType is TSqlTokenType.AsciiStringLiteral or TSqlTokenType.UnicodeStringLiteral) return value;
        if (token.TokenType == TSqlTokenType.QuotedIdentifier)
            value = value.StartsWith('[') ? value[1..^1].Replace("]]", "]") : value[1..^1].Replace("\"\"", "\"");
        return value.ToUpperInvariant();
    }
}
