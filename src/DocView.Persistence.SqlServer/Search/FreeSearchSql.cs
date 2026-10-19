using System.Globalization;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Трактовка свободного поиска с учётом каталога и сопоставление в единственной транзакции SqlFoundSearchStore.</summary>
/// <remarks>Preserves legacy recognition order and last-recognized-date behavior. Candidate type/title sets stay
/// server-side; no document contents or potentially huge ID lists travel to Presentation. All literals are parameters.
/// SQL2008R2 table variables/EXISTS replace legacy per-word synchronous client queries. No DDL or NOLOCK reads.</remarks>
internal static class FreeSearchSql
{
    /// <summary>Регистрирует ограниченные входные параметры и операторы трактовки, возвращая сгруппированное условие.</summary>
    internal static string Compile(FreeSearchCriterion criterion, string key, List<string> declarations, Dictionary<string, object?> parameters)
    {
        declarations.Add($$"""
            DECLARE @{{key}}Types TABLE (Id int PRIMARY KEY);
            DECLARE @{{key}}Titles TABLE (Id int PRIMARY KEY);
            DECLARE @{{key}}NextTypes TABLE (Id int PRIMARY KEY);
            DECLARE @{{key}}NextTitles TABLE (Id int PRIMARY KEY);
            DECLARE @{{key}}Id int = NULL,
            @{{key}}Date datetime = NULL,
            @{{key}}DateOutside bit = 0,
            @{{key}}HasNumber bit = 0;
            """);
        var input = criterion.Input;
        if (input.Original.All(c => c is >= '0' and <= '9') && int.TryParse(input.Original, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0)
        {
            parameters[key + "IdInput"] = id;
            declarations.Add($$"""
                IF EXISTS (
                    SELECT 1
                    FROM dbo.vwДокументы
                    WHERE КодДокумента = @{{key}}IdInput) SET @{{key}}Id = @{{key}}IdInput;
                """);
        }
        var numbers = new List<string>();
        for (int i = 0; i < input.Tokens.Count; i++)
        {
            var token = input.Tokens[i];
            if (token.Kind != FreeSearchTokenKind.Term) continue;
            string word = key + "W" + i;
            string numberMatch = DocumentTextSearchSql.Compile(new(DocumentTextField.Number, token.Text, DocumentTextPosition.PrefixOrSuffix), word, declarations, parameters);
            declarations.Add($$"""
                DECLARE @{{word}}Number bit = 0;
                """);
            numbers.Add($"(@{word}Number=1 AND {numberMatch})");
            bool markedNumber = i > 0 && input.Tokens[i - 1].Kind == FreeSearchTokenKind.NumberMarker;
            string fallback;
            if (!markedNumber && FreeSearchDate.TryParse(token.Text, out var date))
            {
                // Производственная БД хранит datetime; допустимая более ранняя календарная дата не совпадёт с ним, но не должна переполнить параметр.
                bool outside = date.Year < 1753;
                parameters[word + "Date"] = outside ? new DateTime(1753, 1, 1) : date;
                fallback = $$"""
                    SET @{{key}}Date = @{{word}}Date;

                    SET @{{key}}DateOutside = {{(outside ? 1 : 0)}};
                    """;
            }
            else fallback = $$"""
                SET @{{word}}Number = 1;

                SET @{{key}}HasNumber = 1;
                """;
            string lookup = "";
            if (token.Text.Length >= 2)
            {
                string native = DocumentTextSearchSql.Match("t.ТипДокумента", "@" + word + "Text", word + "Type", DocumentTextPosition.Contains, token.Text, declarations);
                string english = native.Replace("t.ТипДокумента", "t.TypeDoc", StringComparison.Ordinal);
                string title = DocumentTextSearchSql.Match("d.НазваниеДокументаRL", "@" + word + "Folded", word + "Title", DocumentTextPosition.Contains, token.Text, declarations);
                lookup = $$"""
                    INSERT @{{key}}NextTypes
                    SELECT t.КодТипаДокумента
                    FROM dbo.ТипыДокументов t
                    WHERE ({{native}}
                        OR {{english}})
                    AND (NOT EXISTS (
                            SELECT 1
                            FROM @{{key}}Types)
                        OR EXISTS (
                            SELECT 1
                            FROM @{{key}}Types x
                            WHERE x.Id = t.КодТипаДокумента));
                    INSERT @{{key}}NextTitles
                    SELECT d.КодДокумента
                    FROM dbo.vwДокументы d
                    WHERE {{title}}
                    AND (NOT EXISTS (
                            SELECT 1
                            FROM @{{key}}Titles)
                        OR EXISTS (
                            SELECT 1
                            FROM @{{key}}Titles x
                            WHERE x.Id = d.КодДокумента));
                    """;
            }
            declarations.Add($$"""
                IF @{{key}}Id IS NOT NULL
                BEGIN
                    SET @{{word}}Number = 1;
                    SET @{{key}}HasNumber = 1;
                END
                ELSE
                BEGIN
                    DELETE @{{key}}NextTypes;
                    DELETE @{{key}}NextTitles;
                    {{lookup}}
                    IF EXISTS (
                        SELECT 1
                        FROM @{{key}}NextTypes)
                    OR EXISTS (
                        SELECT 1
                        FROM @{{key}}NextTitles)
                    BEGIN
                        IF EXISTS (
                            SELECT 1
                            FROM @{{key}}NextTypes)
                        BEGIN
                            DELETE @{{key}}Types;
                            INSERT @{{key}}Types
                            SELECT Id
                            FROM @{{key}}NextTypes;
                        END;
                        IF EXISTS (
                            SELECT 1
                            FROM @{{key}}NextTitles)
                        BEGIN
                            DELETE @{{key}}Titles;
                            INSERT @{{key}}Titles
                            SELECT Id
                            FROM @{{key}}NextTitles;
                        END;
                    END
                    ELSE
                    BEGIN
                        {{fallback}}
                    END;
                END;
                """);
        }
        return $"""
            (d.КодДокумента=@{key}Id OR (
                @{key}DateOutside=0 AND (@{key}Date IS NULL OR d.ДатаДокумента=@{key}Date)
                AND (@{key}HasNumber=0 OR {string.Join(" OR ", numbers)})
                AND ((NOT EXISTS(SELECT 1 FROM @{key}Types) AND NOT EXISTS(SELECT 1 FROM @{key}Titles))
                    OR EXISTS(SELECT 1 FROM @{key}Types x WHERE x.Id=d.КодТипаДокумента)
                    OR EXISTS(SELECT 1 FROM @{key}Titles x WHERE x.Id=d.КодДокумента))))
            """;
    }
}
