using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Uses recorded metadata only, original authorization/triggers and rollback; physical fixture files are untouched.</summary>
[Collection("SQL stand")]
public sealed class ImageMetadataSearchSqlStandTests
{
    [SqlStandFact]
    public async Task RangesFormatsAndStorageApplyToOneAuthorizedImage()
    {
        await using var db=await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT dbo.Хранилища (Хранилище, Parent) VALUES ('DOCVIEW-TEST-metadata-child', 1);
            """);
        int child=Assert.Single(await db.QueryAsync<int>("Test.MetadataStorage","""
            SELECT КодХранилища
            FROM dbo.Хранилища
            WHERE Хранилище = 'DOCVIEW-TEST-metadata-child'
            """,null,default));
        await db.ExecuteAsync("""
            UPDATE dbo.ИзображенияДокументов SET КодХранилища = CASE WHEN КодДокумента = 3 THEN @Child
            ELSE 1
            END,
            ТипИзображения = CASE WHEN КодДокумента = 2 THEN 'PDF'
            ELSE 'TIF'
            END,
            Размер = CASE КодДокумента WHEN 2 THEN 2000 WHEN 5 THEN 0
            ELSE 100
            END,
            Страниц = CASE КодДокумента WHEN 1 THEN 1 WHEN 5 THEN 0
            ELSE 20
            END
            WHERE КодДокумента IN (1, 2, 3, 5);
            INSERT dbo.ИзображенияДокументов (КодДокумента, Сохранил, КодХранилища, ТипИзображения, Страниц, Размер, Изменил,
                Изменено)
            SELECT КодДокумента,
            Сохранил,
            @Child,
            'PDF',
            20,
            2000,
            Изменил,
            Изменено
            FROM dbo.ИзображенияДокументов
            WHERE КодДокумента = 1;
            """,new{Child=child});
        int noImage=Assert.Single(await db.QueryAsync<int>("Test.MetadataFormOnly","""
            DECLARE @New TABLE (Id int);
            INSERT dbo.Документы (КодТипаДокумента) OUTPUT INSERTED.КодДокумента INTO @New VALUES (1);
            INSERT dbo.ДокументыДанные (КодДокумента)
            SELECT Id
            FROM @New;
            SELECT Id
            FROM @New;
            """,null,default));
        var store=new SqlFoundSearchStore(db);
        foreach(var example in ImageMetadataSearchTests.Cases())
        {
            // Synthetic catalog ID 2 maps to the identity allocated by the real catalog trigger.
            var criteria=ImageMetadataSearchTests.Analyze((string)example[0]).Criteria.Select<DocumentCriterion,DocumentCriterion>(x=>
                x is ImageStorageCriterion { StorageId:2 } storage ? new ImageStorageCriterion(child,storage.Descendants,storage.Excluded) : x).ToList();
            criteria.Insert(0,new DocumentIdsCriterion([1,2,3,5,noImage,139,140]));
            await store.SearchCriteriaAsync(new(criteria,FoundSearchMode.Replace),default);
            Assert.Equal((int[])example[1],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        await store.SearchAsync(new([1,3],FoundSearchMode.Replace),default);
        await store.SearchCriteriaAsync(new([new ImageFormatCriterion(StoredImageFormatSelection.Pdf)],FoundSearchMode.Intersect),default);
        Assert.Equal(1,Assert.Single((await store.ReadAsync(new(),default)).Items).DocumentId);
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([2]),new ImageRangeCriterion(ImageMeasurement.Pages,20,20)],FoundSearchMode.Add),default);
        Assert.Equal(new[]{1,2},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
