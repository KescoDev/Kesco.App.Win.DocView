using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DocView.Tests;

// Provider contract assertions concern SQL tokens, rather than the formatter's whitespace choices.
internal static class SqlTokenAssert
{
    internal static void Equal(string expected, string actual)
        => Assert.Equal(Tokens(expected).Select(t => (t.TokenType, t.Text)), Tokens(actual).Select(t => (t.TokenType, t.Text)));

    internal static void StartsWith(string expected, string actual)
    {
        var needle = Tokens(expected); var haystack = Tokens(actual);
        Assert.Equal(needle.Select(t => (t.TokenType, t.Text)), haystack.Take(needle.Length).Select(t => (t.TokenType, t.Text)));
    }

    internal static void EndsWith(string expected, string actual)
    {
        var needle = Tokens(expected); var haystack = Tokens(actual);
        Assert.Equal(needle.Select(t => (t.TokenType, t.Text)), haystack.TakeLast(needle.Length).Select(t => (t.TokenType, t.Text)));
    }

    internal static void Contains(string expected, string actual, StringComparison comparison = StringComparison.Ordinal)
        => Assert.True(Find(expected, actual, comparison), "Expected SQL token sequence was not present: " + expected);

    internal static void DoesNotContain(string expected, string actual, StringComparison comparison = StringComparison.Ordinal)
        => Assert.False(Find(expected, actual, comparison), "Unexpected SQL token sequence was present: " + expected);

    private static bool Find(string expected, string actual, StringComparison comparison)
    {
        var needle = Tokens(expected); var haystack = Tokens(actual);
        for (int offset = 0; offset + needle.Length <= haystack.Length; offset++)
            if (needle.Select((token, i) => token.TokenType == haystack[offset + i].TokenType
                && token.Text.Equals(haystack[offset + i].Text, comparison)).All(equal => equal)) return true;
        return false;
    }

    private static TSqlParserToken[] Tokens(string sql)
    {
        var tokens = new TSql160Parser(true).GetTokenStream(new StringReader(sql), out var errors);
        Assert.Empty(errors);
        return tokens.Where(t => t.TokenType is not TSqlTokenType.WhiteSpace and not TSqlTokenType.EndOfFile).ToArray();
    }
}
