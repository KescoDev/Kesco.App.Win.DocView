using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Actual authorized saved-query view, encoding, original XML and atomic optimistic mutations; all DML rolls back.</summary>
[Collection("SQL stand")]
public sealed class SavedQuerySqlStandTests
{
    [SqlStandFact]
    public async Task OriginalXmlSnapshotsConflictOverwriteAndDeleteUseCurrentOperator()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlSavedQueryStore(db);
        const string original = "<Options> <Option name='находится в Работе' value='42'/><Option name='Название' value='[%]_~'/></Options>";
        var first = await store.SaveAsync(new("DV-SAVED-source", original), default);
        Assert.Equal(SavedQueryOutcome.Completed, first.Outcome);
        var source = (await store.ReadAsync(first.Id!.Value, default))!; Assert.Equal(original, source.Xml);
        var targetReceipt = await store.SaveAsync(new("DV-SAVED-target", "<Options/>"), default);
        var conflict = await store.SaveAsync(new("DV-SAVED-target", original, source), default);
        Assert.Equal(SavedQueryOutcome.NameConflict, conflict.Outcome); Assert.Equal(targetReceipt.Id, conflict.Conflict!.Id);
        var saved = await store.SaveAsync(new("DV-SAVED-target", original, source, conflict.Conflict), default);
        Assert.Equal(first.Id, saved.Id); Assert.Null(await store.ReadAsync(targetReceipt.Id!.Value, default));
        Assert.Equal(SavedQueryOutcome.Changed, (await store.DeleteAsync(source, default)).Outcome);
        var current = (await store.ReadAsync(first.Id.Value, default))!;
        await db.ExecuteAsync("UPDATE dbo.Запросы SET [XML]='<Options changed=\"yes\"/>' WHERE КодЗапроса=@Id", new { current.Id });
        Assert.Equal(SavedQueryOutcome.Changed, (await store.SaveAsync(new("DV-SAVED-new",original,current), default)).Outcome);
        Assert.Equal(SavedQueryOutcome.Changed, (await store.DeleteAsync(current, default)).Outcome);
        current = (await store.ReadAsync(first.Id.Value, default))!;
        Assert.Equal(SavedQueryOutcome.Completed, (await store.DeleteAsync(current, default)).Outcome);
        Assert.Null(await store.ReadAsync(current.Id, default));
        await db.ExecuteAsync("INSERT dbo.Запросы(Запрос,КодСотрудника,[XML]) VALUES('DV-SAVED-other-owner',2,'<Options/>');");
        int other = Assert.Single(await db.QueryAsync<int>("Test.OtherQuery", "SELECT КодЗапроса FROM dbo.Запросы WHERE Запрос='DV-SAVED-other-owner'", null, default));
        Assert.Null(await store.ReadAsync(other, default));
        Assert.DoesNotContain((await store.ListAsync(new(), default)).Items, x=>x.Id==other);
        Assert.Equal(SavedQueryOutcome.Missing, (await store.DeleteAsync(new(other,"DV-SAVED-other-owner","<Options/>"), default)).Outcome);
    }
    [SqlStandFact]
    public async Task EncodingLossAmbiguousNamesAndAbsentIdentityAreExplicitWithoutWrites()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlSavedQueryStore(db);
        var row = await store.SaveAsync(new("DV-SAVED-safe", "<Options/>"), default);
        var source = (await store.ReadAsync(row.Id!.Value, default))!;
        Assert.Equal(SavedQueryOutcome.EncodingUnsupported, (await store.SaveAsync(new("emoji 😀",source.Xml,source),default)).Outcome);
        Assert.Equal(SavedQueryOutcome.EncodingUnsupported, (await store.SaveAsync(new(source.Name,"<Options value='😀'/>",source),default)).Outcome);
        Assert.Equal(source, await store.ReadAsync(source.Id, default));
        await db.ExecuteAsync("INSERT dbo.Запросы(Запрос,КодСотрудника,[XML]) VALUES('DV-SAVED-duplicate',1,'<Options/>'),('DV-SAVED-duplicate',1,'<Options/>');");
        Assert.Equal(SavedQueryOutcome.AmbiguousName, (await store.SaveAsync(new("DV-SAVED-duplicate","<Options/>"),default)).Outcome);
        await db.ExecuteAsync("UPDATE Инвентаризация.dbo.Сотрудники SET SID=NULL WHERE КодСотрудника=1;");
        Assert.Equal(SavedQueryOutcome.NoOperator, (await store.SaveAsync(new("unavailable","<Options/>"),default)).Outcome);
        Assert.Null(await store.ReadAsync(source.Id,default)); Assert.Empty((await store.ListAsync(new(),default)).Items);
    }
}
