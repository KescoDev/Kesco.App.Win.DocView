using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Actual source similarity keys, visible-only candidates and unchanged found results on the rollback stand.</summary>
[Collection("SQL stand")]
public sealed class SimilarDocumentsSqlStandTests
{
    [SqlStandFact]
    public async Task ExactNumberTypeDatePersonsFindVisibleCopyButNeverHiddenCopyOrCurrentDocument()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            UPDATE target SET КодТипаДокумента = source.КодТипаДокумента,
            НомерДокумента = source.НомерДокумента,
            ДатаДокумента = source.ДатаДокумента
            FROM dbo.Документы target
            JOIN dbo.Документы source ON source.КодДокумента = 125
            WHERE target.КодДокумента IN (126, 139);
            INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица) VALUES (126, 1),
            (126, 2),
            (139, 1),
            (139, 2);
            -- Original editor/person triggers grant the modifying actor; revoke that fixture grant after seeding the hidden candidate.
            DELETE dbo.ПраваДокументы
            WHERE КодДокумента = 139
            AND КодСотрудника = 1;
            """);
        var origin = new WorkDocumentContext(new(1)); var properties = new DocumentPropertyService(new SqlDocumentPropertyStore(db), NullLogger<DocumentPropertyService>.Instance);
        var before = (await properties.ReadAsync(origin, 125, default))!;
        Assert.Null(await properties.ReadAsync(new DocumentNodeContext(139), 139, default));
        var review = (await properties.ReviewAsync(origin, before, DocumentPropertyRulesTests.Draft(before), default))!;
        var foundBefore = await db.QueryAsync<int>("Test.Found", """
            SELECT КодДокумента
            FROM dbo.ДокументыНайденные
            WHERE КодСотрудника = 1
            ORDER BY КодДокумента
            """, null, default);
        var service = new SimilarDocumentService(new SqlSimilarDocumentReader(db), NullLogger<SimilarDocumentService>.Instance);
        var page = await service.ReadAsync(review, SimilarDocumentMode.TypeDefault, new(0, 100), default); Assert.NotNull(page);
        Assert.Contains(page.Items, x => x.DocumentId == 126); Assert.DoesNotContain(page.Items, x => x.DocumentId is 125 or 139);
        Assert.Equal(foundBefore, await db.QueryAsync<int>("Test.Found", """
            SELECT КодДокумента
            FROM dbo.ДокументыНайденные
            WHERE КодСотрудника = 1
            ORDER BY КодДокумента
            """, null, default));
        Assert.Null(await new SqlSimilarDocumentReader(db).ReadAsync(new(new WorkDocumentContext(new(2)), 125, before.Values.TypeId,
            before.Values.Number, before.Values.Date, [1, 2]), new(0, 100), default));
    }
}
