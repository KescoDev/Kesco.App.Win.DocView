using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Checks searchable signature semantics using valid writes through original triggers; all fixture DML rolls back.</summary>
/// <remarks>The trigger supplies actual author/date and validates substitution and mark coordinates.
/// Damaged historical null-image DSP rows and stamp rights are covered separately by simulator truth tables.</remarks>
[Collection("SQL stand")]
public sealed class ExtendedSignatureSqlStandTests
{
    [SqlStandFact]
    public async Task ActualAuthorRepresentedAuthorAndSignatureScopesUseTheSameValidatedRow()
    {
        await using var db = await Fixture.CreateAsync();
        await db.GrantAsync(0);
        await db.ExecuteAsync("""
            IF EXISTS (
                SELECT 1
                FROM dbo.ПодписиДокументов
                WHERE КодДокумента IN (123, 124, 125))
            RAISERROR ('Signature fixture requires empty signature rows', 16, 1);
            INSERT dbo.ДокументыДанные (КодДокумента) VALUES (125);
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи, Page, X, Y, Zoom)
            SELECT 123,
            КодИзображенияДокументаОсновного,
            1,
            101,
            1,
            0,
            0,
            100
            FROM dbo.Документы
            WHERE КодДокумента = 123;
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи)
            SELECT 124,
            КодИзображенияДокументаОсновного,
            2,
            0
            FROM dbo.Документы
            WHERE КодДокумента = 124;
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи)
            SELECT 124,
            КодИзображенияДокументаОсновного,
            2,
            2
            FROM dbo.Документы
            WHERE КодДокумента = 124;
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи, Page, X, Y, Zoom)
            SELECT 124,
            КодИзображенияДокументаОсновного,
            1,
            101,
            1,
            0,
            0,
            100
            FROM dbo.Документы
            WHERE КодДокумента = 124;
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи) VALUES (125, 2, 1);
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи)
            SELECT 125,
            КодИзображенияДокументаОсновного,
            1,
            0
            FROM dbo.Документы
            WHERE КодДокумента = 125;
            """);
        var store = new SqlFoundSearchStore(db);
        async Task Check(string options, params int[] expected)
        {
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([123,124,125]),
                ..ExtendedSignatureSearchTests.Parse(options)], FoundSearchMode.Replace), default);
            Assert.Equal(expected, (await store.ReadAsync(new(), default)).Items.Select(x => x.DocumentId));
        }
        await Check("<Option name='Image.Sing.Подписан'/>",124,125);
        await Check("<Option name='Image.Sing.Подписан' value='1,2' mode='and'/>",124);
        await Check("<Option name='Image.Sing.Подписан' value='1,2,3' mode='and'/>");
        await Check("<Option name='EForm.Sing.Подписан'/>",125);
        await Check("<Option name='EForm.Sing.Подписан' Separate='False'/>",123,124,125);
        await Check("<Option name='EForm.Sing.Выполнен' value='1'/>",125);
        // Unlike document completion status, this signature criterion also accepts the represented author.
        await Check("<Option name='EForm.Sing.Выполнен' value='2'/>",125);
        await Check("<Option name='EForm.NoSing.НеВыполнен'/>",123,124);
        await Check("<Option name='Image.Sing.УстановленДСП' value='1'/>",123,124);
        await Check("<Option name='Image.Sing.УстановленДСП' value='2'/>");
        await Check("<Option name='Image.NoSign.НеДСП'/>",125);
        await Check("<Option name='Image.Sing.Аннулировано' value='1,2' mode='and'/>",124);
        await Check("<Option name='Image.Sing.Аннулировано' value='1,2,3' mode='and'/>");
        await Check("<Option name='Image.NoSing.НеАннулирован' Separate='False'/>",123,125);
        var day = Assert.Single(await db.QueryAsync<DateTime>("Test.SignatureDay",
            """
                SELECT CONVERT (date, MIN (Дата))
                FROM dbo.ПодписиДокументов
                WHERE КодДокумента = 124
                """, null, default));
        string date = day.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
        await Check($"<Option name='Image.Sing.Аннулировано' value='2'/><Option name='Image.Sing.ДатаАннулирования' min='{date}' max='{date}'/>",124);
        await Check($"<Option name='Image.Sing.Аннулировано' value='3'/><Option name='Image.Sing.ДатаАннулирования' min='{date}' max='{date}'/>");
    }
}
