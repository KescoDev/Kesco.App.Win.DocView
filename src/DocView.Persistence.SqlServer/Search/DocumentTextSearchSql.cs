using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Compiles title/number rules against authorized document rows, including the existing RL/type-name contract.</summary>
/// <remarks>Only generates parameterized SQL2008R2 syntax. The owning found-store transaction executes it through
/// DataAccess. The existing database function normalizes one input copy, not each indexed document RL value.</remarks>
internal static class DocumentTextSearchSql
{
    /// <summary>Returns one parenthesized predicate so title fallback or number suffix cannot bypass other conditions.</summary>
    internal static string Compile(DocumentTextCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters)
    {
        if (criterion.Value.Length == 0)
            return criterion.Field == DocumentTextField.Title ? "d.НазваниеДокументаRL<>N''" : "d.НомерДокумента=''";
        parameters[key + "Text"] = criterion.Value;
        declarations.Add($$"""
            DECLARE @{{key}}Folded nvarchar (max) = Инвентаризация.dbo.fn_ReplaceRusLat (@{{key}}Text);
            """);
        string own = Match(criterion.Field == DocumentTextField.Title ? "d.НазваниеДокументаRL" : "d.НомерДокументаRL",
            "@" + key + "Folded", key + "Own", criterion.Position, criterion.Value, declarations,
            criterion.Field == DocumentTextField.Number ? "d.НомерДокументаRLReverse" : null);
        if (criterion.Field == DocumentTextField.Number) return own;
        // Legacy type fallback compares the type's native/English names without RL conversion.
        string native = Match("t.ТипДокумента", "@" + key + "Text", key + "Type", criterion.Position, criterion.Value, declarations);
        string english = native.Replace("t.ТипДокумента", "t.TypeDoc", StringComparison.Ordinal);
        return $"({own} OR (d.НазваниеДокументаRL=N'' AND EXISTS(SELECT 1 FROM dbo.ТипыДокументов t WHERE t.КодТипаДокумента=d.КодТипаДокумента AND ({native} OR {english}))))";
    }

    /// <summary>Escapes the normalized parameter copy once, retaining long literals through position comparison.</summary>
    internal static string Match(string field, string input, string key, DocumentTextPosition position, string original,
        List<string> declarations, string? reversedField = null)
    {
        int escapedLength = original.Length + original.Count(c => c is '~' or '%' or '_' or '[');
        int wildcardLength = position == DocumentTextPosition.Contains ? 2 : 1;
        if (escapedLength + wildcardLength > 4000)
            return position switch
            {
                DocumentTextPosition.Contains => $"CHARINDEX({input},{field})>0",
                DocumentTextPosition.Prefix => $"CHARINDEX({input},{field})=1",
                _ => $"(CHARINDEX({input},{field})=1 OR CHARINDEX(REVERSE({input}),{reversedField})=1)"
            };
        static string Escape(string source) => $"REPLACE(REPLACE(REPLACE(REPLACE({source},N'~',N'~~'),N'%',N'~%'),N'_',N'~_'),N'[',N'~[')";
        declarations.Add($$"""
            DECLARE @{{key}}Esc nvarchar (max) = {{Escape(input)}};
            """);
        // Reverse the literal before escaping, preserving the legacy indexed reverse-number path.
        if (position == DocumentTextPosition.PrefixOrSuffix)
            declarations.Add($$"""
                DECLARE @{{key}}ReverseEsc nvarchar (max) = {{Escape("REVERSE(" + input + ")")}};
                """);
        string escaped = "@" + key + "Esc";
        return position switch
        {
            DocumentTextPosition.Contains => $"{field} LIKE N'%'+{escaped}+N'%' ESCAPE N'~'",
            DocumentTextPosition.Prefix => $"{field} LIKE {escaped}+N'%' ESCAPE N'~'",
            _ => $"({field} LIKE {escaped}+N'%' ESCAPE N'~' OR {reversedField} LIKE @{key}ReverseEsc+N'%' ESCAPE N'~')"
        };
    }
}
