using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Формирует правила названия и номера для разрешённых строк документов, включая существующий контракт RL и имени типа.</summary>
/// <remarks>Only generates parameterized SQL2008R2 syntax. The owning found-store transaction executes it through
/// DataAccess. The existing database function normalizes one input copy, not each indexed document RL value.</remarks>
internal static class DocumentTextSearchSql
{
    /// <summary>Возвращает условие в скобках, чтобы подстановка названия и окончание номера не обходили остальные условия.</summary>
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
        // Прежний резервный выбор типа сравнивает собственное и английское имена типа без преобразования RL.
        string native = Match("t.ТипДокумента", "@" + key + "Text", key + "Type", criterion.Position, criterion.Value, declarations);
        string english = native.Replace("t.ТипДокумента", "t.TypeDoc", StringComparison.Ordinal);
        return $"({own} OR (d.НазваниеДокументаRL=N'' AND EXISTS(SELECT 1 FROM dbo.ТипыДокументов t WHERE t.КодТипаДокумента=d.КодТипаДокумента AND ({native} OR {english}))))";
    }

    /// <summary>Однократно экранирует нормализованную копию параметра, сохраняя длинные буквальные значения сравнением позиций.</summary>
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
        // Обращаем литерал до экранирования, сохраняя прежний индексированный поиск по обратному номеру.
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
