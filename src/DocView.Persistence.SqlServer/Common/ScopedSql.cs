using System.Text.RegularExpressions;

namespace DocView.Persistence.SqlServer;

/// <summary>Разделяет пространства SQL-переменных поставщика, чтобы независимо зафиксированные источники документов не разделяли параметры.</summary>
/// <remarks>Used by B11 endpoint checks. Input is fixed SQL from this assembly, never user-supplied SQL. Quoted strings,
/// bracketed identifiers and comments are preserved, including XML attribute names and server @@ variables. Values remain
/// separately bound by DataAccess; this helper is not escaping or permission validation.</remarks>
internal static partial class ScopedSql
{
    internal static string Prefix(string sql, string prefix)
    {
        if (prefix is not ("Root" or "Target" or "Other")) throw new ArgumentException("Unknown internal SQL scope.", nameof(prefix));
        return Tokens().Replace(sql, match => match.Groups["variable"].Success ? "@" + prefix + match.Groups["variable"].Value : match.Value);
    }

    [GeneratedRegex(@"'(?:''|[^'])*'|--[^\r\n]*|/\*[\s\S]*?\*/|\[(?:\]\]|[^\]])*\]|(?<!@)@(?<variable>[\p{L}_][\p{L}\p{Nd}_]*)", RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();
}
