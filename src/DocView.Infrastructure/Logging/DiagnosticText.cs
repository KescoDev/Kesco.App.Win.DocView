using System.Text.RegularExpressions;

namespace DocView.Infrastructure;

/// <summary>Ограниченный диагностический текст, общий для приёмников и уведомлений; объекты не сериализует.</summary>
public static class DiagnosticText
{
    private static readonly Regex Connection = new(@"\b(server|data\s+source|initial\s+catalog|user\s+id)\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Secrets = new("(?i)(password|passwd|pwd|passphrase|token|secret|cookie|api[-_ ]?key|authorization|private[-_ ]?key)\\s*[:=]\\s*(\"[^\"]*\"|'[^']*'|[^;\\r\\n,]+)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Bearer = new(@"(?i)\bBearer\s+[^\s,;]+", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    /// <summary>Удаляет присваивания учётных данных, токены доступа, закрытые ключи и полные значения соединений.</summary>
    public static string Protect(string? text)
    {
        if (text is null) return "";
        if (text.Length > 8192) text = text[..8192];
        int connectionFields = Connection.Matches(text).Count;
        if (connectionFields >= 2 || connectionFields != 0 && Secrets.IsMatch(text)) return "[CONNECTION_STRING_REMOVED]";
        if (text.Contains("-----BEGIN", StringComparison.Ordinal)) return "[KEY_REMOVED]";
        text = Secrets.Replace(text, "$1=[REDACTED]"); text = Bearer.Replace(text, "Bearer [REDACTED]");
        return string.Concat(text.Select(value => char.IsControl(value) ? ' ' : value));
    }
}
