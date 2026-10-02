using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture=DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>B10 SQL2022 mapping/authority integration on rollback-only data with the original schema/triggers.</summary>
[Collection("SQL stand")]
public sealed class DocumentViewerContentSqlStandTests
{
    [SqlStandFact]
    public async Task NonMainImageMapsCompleteAuditAndRotationWithoutReplacingIdentity()
    {
        await using var db=await Fixture.CreateAsync();var reader=new SqlDocumentContentReader(db,Environment.MachineName);var scope=new WorkDocumentContext(new(1));
        var before=await reader.ReadAsync(scope,125,default);Assert.NotNull(before);Assert.NotEmpty(before.Images);
        int added=Assert.Single(await db.QueryAsync<int>("Test.ContentExtraVersion","""
            DECLARE @New TABLE(Id int);
            INSERT dbo.ИзображенияДокументов(КодДокумента,Сохранил,КодХранилища,ТипИзображения,Страниц,Размер,Изменил,Изменено)
                OUTPUT INSERTED.КодИзображенияДокумента INTO @New
                SELECT TOP(1) КодДокумента,Сохранил,КодХранилища,'PDF',3,1000,Изменил,GETUTCDATE()
                FROM dbo.ИзображенияДокументов WHERE КодДокумента=125;
            SELECT Id FROM @New;
            """,null,default));
        // Original rotation trigger requires a signed rendition; seed the signature only inside this rollback transaction.
        await db.ExecuteAsync("INSERT dbo.ПодписиДокументов(КодДокумента,КодИзображенияДокумента,КодСотрудникаЗА,ТипПодписи) VALUES(125,@Image,1,2); INSERT dbo.ИзображенияДокументовСтраницы(КодИзображенияДокумента,НомерСтраницы,УголПоворота) VALUES(@Image,2,90);",new{Image=added});
        var snapshot=await reader.ReadAsync(scope,125,default);Assert.NotNull(snapshot);Assert.Equal(before.MainImageId,snapshot.MainImageId);
        var image=Assert.Single(snapshot.Images,x=>x.ImageId==added);Assert.Equal("PDF",image.Format);Assert.Equal(1000,image.Bytes);Assert.Equal(3,image.Pages);
        Assert.True(image.SavedBy>0);Assert.True(image.ModifiedBy>0);Assert.True(image.StorageModifiedBy>0);
        var page=await reader.ReadPageAsync(scope,125,added,1,default);Assert.NotNull(page);Assert.Equal(added,page.Image.ImageId);Assert.Equal(1,page.StoredQuarterTurns);
        Assert.Null(await reader.ReadPageAsync(scope,124,added,1,default));
        Assert.Empty((await ((IArchiveLocationProvider)reader).ReadAsync(scope,125,added,default))!);
    }
    [SqlStandFact]
    public async Task WorkRevocationClearsCatalogExactPageCopiesAndFormMetadataUnderSameContext()
    {
        await using var db=await Fixture.CreateAsync();var reader=new SqlDocumentContentReader(db,Environment.MachineName);var scope=new WorkDocumentContext(new(1));
        var snapshot=await reader.ReadAsync(scope,125,default);Assert.NotNull(snapshot);int image=snapshot.Images[0].ImageId;
        await db.ExecuteAsync("DELETE dbo.ДокументыВРаботе WHERE КодСотрудника=1 AND КодДокумента=125;");
        Assert.Null(await reader.ReadAsync(scope,125,default));Assert.Null(await reader.ReadPageAsync(scope,125,image,0,default));
        Assert.Null(await ((IArchiveLocationProvider)reader).ReadAsync(scope,125,image,default));Assert.Null(await reader.ReadFormAsync(scope,125,default));
    }
    [SqlStandFact]
    public async Task SubstitutionScopeRechecksGrantAndMainPointerDoesNotProveDataPresence()
    {
        await using var db=await Fixture.CreateAsync();var reader=new SqlDocumentContentReader(db,Environment.MachineName);var scope=new WorkDocumentContext(new(2,4));
        Assert.Null(await reader.ReadAsync(scope,139,default));await db.GrantAsync(0);
        var snapshot=await reader.ReadAsync(scope,139,default);Assert.NotNull(snapshot);Assert.NotEmpty(snapshot.Images);
        await db.ExecuteAsync("INSERT dbo.ДокументыДанные(КодДокумента) VALUES(139); UPDATE dbo.Документы SET КодИзображенияДокументаОсновного=NULL WHERE КодДокумента=139;");
        snapshot=await reader.ReadAsync(scope,139,default);Assert.NotNull(snapshot);Assert.True(snapshot.HasElectronicData);Assert.Null(snapshot.MainImageId);
        Assert.NotEmpty(snapshot.Images);var form=await reader.ReadFormAsync(scope,139,default);Assert.NotNull(form);Assert.True(form.HasElectronicData);Assert.True(form.HasImages);
        await db.ResetGrantAsync();Assert.Null(await reader.ReadAsync(scope,139,default));
    }
    [SqlStandFact]
    public async Task CorruptStoredFormatIsIntegrityErrorRatherThanEmptyOrAnotherVariant()
    {
        await using var db=await Fixture.CreateAsync();var reader=new SqlDocumentContentReader(db,Environment.MachineName);
        await db.ExecuteAsync("UPDATE dbo.ИзображенияДокументов SET ТипИзображения='JPG' WHERE КодДокумента=125;");
        await Assert.ThrowsAsync<InvalidDataException>(()=>reader.ReadAsync(new WorkDocumentContext(new(1)),125,default));
    }
}
