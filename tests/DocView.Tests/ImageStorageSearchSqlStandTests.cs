using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Real storage-tree triggers and image authorization, isolated in a rollback transaction without DDL.</summary>
[Collection("SQL stand")]
public sealed class ImageStorageSearchSqlStandTests
{
    [SqlStandFact]
    public async Task InclusiveSubtreesExclusionAndMissingRootsKeepAtomicFoundModes()
    {
        await using var db=await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT dbo.Хранилища (Хранилище, Parent) VALUES ('DOCVIEW-TEST-child', 1);
            """);
        int child=Assert.Single(await db.QueryAsync<int>("Test.StorageChild","""
            SELECT КодХранилища
            FROM dbo.Хранилища
            WHERE Хранилище = 'DOCVIEW-TEST-child'
            """,null,default));
        await db.ExecuteAsync("""
            INSERT dbo.Хранилища (Хранилище, Parent) VALUES ('DOCVIEW-TEST-grandchild', @Child),
            ('DOCVIEW-TEST-other-root', NULL);
            """,new{Child=child});
        int grandchild=Assert.Single(await db.QueryAsync<int>("Test.StorageGrandchild","""
            SELECT КодХранилища
            FROM dbo.Хранилища
            WHERE Хранилище = 'DOCVIEW-TEST-grandchild'
            """,null,default));
        int other=Assert.Single(await db.QueryAsync<int>("Test.OtherStorage","""
            SELECT КодХранилища
            FROM dbo.Хранилища
            WHERE Хранилище = 'DOCVIEW-TEST-other-root'
            """,null,default));
        await db.ExecuteAsync("""
            UPDATE dbo.ИзображенияДокументов SET КодХранилища = CASE КодДокумента WHEN 2 THEN @Child WHEN 3 THEN @Grandchild WHEN 5 THEN @Other
            ELSE 1
            END
            WHERE КодДокумента IN (1, 2, 3, 4, 5);
            INSERT dbo.ИзображенияДокументов (КодДокумента, Сохранил, КодХранилища, ТипИзображения, Страниц, Размер, Изменил,
                Изменено)
            SELECT КодДокумента,
            Сохранил,
            @Child,
            ТипИзображения,
            Страниц,
            Размер,
            Изменил,
            Изменено
            FROM dbo.ИзображенияДокументов
            WHERE КодДокумента = 4;
            """,new{Child=child,Grandchild=grandchild,Other=other});
        int noImage=Assert.Single(await db.QueryAsync<int>("Test.FormOnly","""
            DECLARE @New TABLE (Id int);
            INSERT dbo.Документы (КодТипаДокумента) OUTPUT INSERTED.КодДокумента INTO @New VALUES (1);
            INSERT dbo.ДокументыДанные (КодДокумента)
            SELECT Id
            FROM @New;
            SELECT Id
            FROM @New;
            """,null,default));
        var store=new SqlFoundSearchStore(db);
        async Task Check(ImageStorageCriterion criterion,int[] expected)
        {
            await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3,4,5,noImage,139,140]),criterion],FoundSearchMode.Replace),default);
            Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        await Check(new(1),[1,4]);
        await Check(new(1,true),[1,2,3,4]);
        await Check(new(child,true),[2,3,4]);
        await Check(new(0),[1,2,3,4,5]);
        await Check(new(1,excluded:true),[2,3,5]);
        await Check(new(child,excluded:true),[1,3,5]);
        await Check(new(0,excluded:true),[]);
        await Check(new(999999999,excluded:true),[1,2,3,4,5]);
        await Check(new(999999999),[]);
        await Check(new(999999999,true),[]);
        foreach(var mode in Enum.GetValues<FoundSearchMode>())
        {
            await store.SearchAsync(new([1,2],FoundSearchMode.Replace),default);
            await store.SearchCriteriaAsync(new([new ImageStorageCriterion(999999999,true)],mode),default);
            Assert.Equal(mode==FoundSearchMode.Add?new[]{1,2}:[],(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
        }
        await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2,3,4,5]),new ImageStorageCriterion(1,true),new ImageStorageCriterion(1,excluded:true)],FoundSearchMode.Replace),default);
        Assert.Equal(new[]{2,3},(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
}
