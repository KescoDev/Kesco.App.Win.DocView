using System.Data;
using System.Text;
using Laan.Sql.Formatter;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DocView.DataAccess;

/// <summary>Человекочитаемый SQL для сопровождения исходников и фактической серверной команды с неизменными лексемами SQL.</summary>
public static class SqlTextFormatting
{
    internal static void PrepareCommand(IDbCommand command)
        => command.CommandText = Format(command.CommandText, command.CommandType);

    private static readonly object gate = new();
    private static readonly Dictionary<string, string> cache = new(StringComparer.Ordinal);
    private static int cachedCharacters;
    private static readonly Lazy<FormattingOptions> options = new(() =>
    {
        string config = Path.Combine(AppContext.BaseDirectory, ".sqlformat.json");
        try
        {
            if (File.Exists(config))
            {
                var loaded = FormattingOptionsLoader.LoadFromFile(config); loaded.Validate(); return loaded;
            }
        }
        catch (Exception) { /* Ошибочная настройка форматирования не должна нарушать операцию базы данных. */ }
        return new FormattingOptions
        {
            IndentSize = 4, UseSpaces = true, MaxLineLength = 120,
            KeywordCasing = Laan.Sql.Formatter.KeywordCasing.Upper, BracketSpacing = BracketSpacing.NoSpaces,
            BlankLinesBetweenClauses = 1, MaxInlineSelectColumns = 1, MaxInlineInsertColumns = 1
        };
    });

    /// <summary>Форматирует текстовые команды; имена хранимых процедур и другие виды команд не меняет.</summary>
    public static string Format(string sql, CommandType type = CommandType.Text)
    {
        if (type != CommandType.Text || string.IsNullOrWhiteSpace(sql)) return sql;
        lock (gate) if (cache.TryGetValue(sql, out var existing)) return existing;
        int first = 0, last = sql.Length;
        while (first < last && char.IsWhiteSpace(sql[first])) first++;
        while (last > first && char.IsWhiteSpace(sql[last - 1])) last--;
        string result = sql[..first] + FormatUncached(sql[first..last]) + sql[last..];
        if (sql.Length + result.Length <= 65536)
        {
            lock (gate)
            {
                // Ограниченное запоминание: повторная навигация страниц никогда не разбирает допущенную команду заново.
                if (cache.Count >= 256 || cachedCharacters + sql.Length + result.Length > 524288)
                { cache.Clear(); cachedCharacters = 0; }
                if (cache.TryAdd(sql, result)) cachedCharacters += sql.Length + result.Length;
            }
        }
        return result;
    }

    private static string FormatUncached(string sql)
    {
        var original = Tokens(sql);
        if (original is null) return sql;
        try
        {
            // Однократно загружаем поставленную конфигурацию проекта без поиска в текущем или домашнем каталоге пользователя.
            var engine = new FormattingEngine(options.Value);
            var formatted = engine.Execute(sql).Trim();
            var proposed = Tokens(formatted);
            if (proposed is not null && SameTokens(original, proposed, allowKeywordCasing: true))
            {
                // Сохраняем точное исходное написание элементов даже на сервере с учётом регистра.
                var output = new StringBuilder(formatted);
                for (int i = proposed.Count - 1; i >= 0; i--)
                    output.Remove(proposed[i].Offset, proposed[i].Text.Length).Insert(proposed[i].Offset, original[i].Text);
                return CleanWhitespace(output.ToString());
            }
        }
        catch (Exception) { /* Неподдерживаемая грамматика форматирования не должна нарушать или переписывать операцию базы данных. */ }
        // Laan поддерживает не все прежние пакеты T-SQL. В этом случае размещаем только исходные лексические элементы.
        var fallback = Layout(original);
        var fallbackTokens = Tokens(fallback);
        return fallbackTokens is not null && SameTokens(original, fallbackTokens, false) ? CleanWhitespace(fallback) : sql;
    }

    private static string CleanWhitespace(string sql)
    {
        var tokens = new TSql160Parser(true).GetTokenStream(new StringReader(sql), out _);
        var result = new StringBuilder();
        foreach (var token in tokens.Where(t => t.TokenType != TSqlTokenType.EndOfFile))
        {
            if (token.TokenType != TSqlTokenType.WhiteSpace) { result.Append(token.Text); continue; }
            var lines = token.Text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                if (i < lines.Length - 1) result.Append(lines[i].TrimEnd(' ', '\t', '\r')).Append('\n');
                else result.Append(lines[i]);
        }
        return result.ToString();
    }

    private static List<TSqlParserToken>? Tokens(string sql)
    {
        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        var tokens = parser.GetTokenStream(new StringReader(sql), out var errors);
        return errors.Count == 0 ? tokens.Where(t => t.TokenType is not TSqlTokenType.WhiteSpace and not TSqlTokenType.EndOfFile).ToList() : null;
    }

    private static bool SameTokens(List<TSqlParserToken> left, List<TSqlParserToken> right, bool allowKeywordCasing)
    {
        if (left.Count != right.Count) return false;
        for (int i = 0; i < left.Count; i++)
        {
            if (left[i].TokenType != right[i].TokenType) return false;
            var comparison = allowKeywordCasing && left[i].IsKeyword()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!left[i].Text.Equals(right[i].Text, comparison)) return false;
            if (i > 0 && Operators(left[i - 1].Text, left[i].Text) &&
                (left[i - 1].Offset + left[i - 1].Text.Length == left[i].Offset) !=
                (right[i - 1].Offset + right[i - 1].Text.Length == right[i].Offset)) return false;
        }
        return true;
    }

    private static bool Operators(string left, string right) => left.All(c => "=<>!~+-*/%|&^:".Contains(c))
        && right.All(c => "=<>!~+-*/%|&^:".Contains(c));

    private static string Layout(List<TSqlParserToken> tokens)
    {
        var result = new StringBuilder(); int depth = 0, block = 0, column = 0;
        string previous = "";
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i]; string text = token.Text;
            string keyword = token.IsKeyword() ? text.ToUpperInvariant() : "";
            if (text == ")") depth = Math.Max(0, depth - 1);
            if (keyword == "END") block = Math.Max(0, block - 1);
            bool clause = keyword is "SELECT" or "FROM" or "WHERE" or "JOIN" or "LEFT" or "RIGHT" or "INNER" or "OUTER"
                or "GROUP" or "ORDER" or "HAVING" or "UNION" or "UPDATE" or "INSERT" or "DELETE" or "DECLARE"
                or "IF" or "BEGIN" or "END" or "ELSE" or "RETURN" or "RAISERROR" or "EXEC" or "GO";
            bool newline = result.Length > 0 && (clause || text.Equals("GO", StringComparison.OrdinalIgnoreCase) || keyword is "AND" or "OR" || previous is ";" or "BEGIN" or "GO" ||
                previous == "," && depth == 0 || column > 110 && previous == "," ||
                i > 0 && tokens[i - 1].TokenType == TSqlTokenType.SingleLineComment);
            if (newline)
            {
                result.Append('\n').Append(' ', 4 * (block + depth)); column = 4 * (block + depth);
            }
            else if (result.Length > 0 && text is not "," and not "." and not ")" and not ";" && previous is not "." and not "("
                && !(i > 0 && Operators(tokens[i - 1].Text, text) && tokens[i - 1].Offset + tokens[i - 1].Text.Length == token.Offset))
            { result.Append(' '); column++; }
            result.Append(text); column += text.Length;
            if (text == "(") depth++;
            if (keyword == "BEGIN" && (i + 1 == tokens.Count || !tokens[i + 1].Text.Equals("TRANSACTION", StringComparison.OrdinalIgnoreCase)
                && !tokens[i + 1].Text.Equals("TRAN", StringComparison.OrdinalIgnoreCase))) block++;
            previous = keyword == "BEGIN" || text.Equals("GO", StringComparison.OrdinalIgnoreCase) ? text.ToUpperInvariant() : text;
        }
        return result.ToString();
    }
}
