using DocView.Domain;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using Fixture=DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>List/recipient business DML on guarded synthetic data, always rolled back with original triggers enabled.</summary>
[Collection("SQL stand")]
public sealed class MailingListSqlStandTests
{
    [SqlStandFact]
    public async Task FailedCancelledAndTimedOutReplacementRollBackAndConcurrentSharingPreservesMembers()
    {
        var db=FolderCreateSqlStandTests.Executor();await FolderCreateSqlStandTests.Guard(db);
        var store=new SqlMailingListStore(db);string marker="DV-ML-"+Guid.NewGuid().ToString("N");int? id=null;
        try
        {
            id=await store.SaveAsync(null,marker,[2],default);Assert.NotNull(id);
            await store.ShareAsync(id.Value,[3],default);
            var failing=new SqlMailingListStore(new AfterWrite(db,"RAISERROR('Synthetic mailing failure',16,1);"));
            await Assert.ThrowsAsync<MailingListException>(()=>failing.SaveAsync(id,marker+"-failed",[1],default));
            var details=(await store.GetAsync(id.Value,default))!;Assert.Equal(marker,details.List.Name);Assert.Equal(2,Assert.Single(details.Members).Id);
            var delayed=new SqlMailingListStore(new AfterWrite(db,"WAITFOR DELAY '00:00:05';"));
            using(var cancellation=new CancellationTokenSource(TimeSpan.FromMilliseconds(500)))
                await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>delayed.SaveAsync(id,marker+"-cancelled",[1],cancellation.Token));
            Assert.Equal(marker,(await store.GetAsync(id.Value,default))!.List.Name);
            var timedOut=new SqlMailingListStore(new AfterWrite(FolderCreateSqlStandTests.Executor(1),"WAITFOR DELAY '00:00:05';"));
            await Assert.ThrowsAsync<MailingListException>(()=>timedOut.ShareAsync(id.Value,[1],default));
            Assert.Equal(3,Assert.Single((await store.GetAsync(id.Value,default))!.SharedWith).Id);
            await Task.WhenAll(store.SaveAsync(id,marker+"-concurrent",[3],default),store.ShareAsync(id.Value,[2],default));
            details=(await store.GetAsync(id.Value,default))!;Assert.Equal(3,Assert.Single(details.Members).Id);Assert.Equal(2,Assert.Single(details.SharedWith).Id);
        }
        finally{if(id.HasValue){await FolderCreateSqlStandTests.Guard(db);await store.DeleteAsync(id.Value,default);}}
        Assert.Null(await store.GetAsync(id!.Value,default));
    }
    [SqlStandFact]
    public async Task OwnCrudSeparatesMembersFromSharesAndDeletesDependentRows()
    {
        await using var db=await Fixture.CreateAsync();var store=new SqlMailingListStore(db);
        int id=(await store.SaveAsync(null,"DV-ML-own",[2,3],default))!.Value;
        var details=await store.GetAsync(id,default);Assert.NotNull(details);Assert.True(details.List.CanEdit);
        Assert.Equal(new[]{2,3},details.Members.Select(x=>x.Id).Order());Assert.Empty(details.SharedWith);
        Assert.True(await store.ShareAsync(id,[2],default));
        Assert.Equal(id,await store.SaveAsync(id," DV-ML-renamed ",[3],default));
        details=await store.GetAsync(id,default);Assert.Equal(" DV-ML-renamed ",details!.List.Name);
        Assert.Equal(3,Assert.Single(details.Members).Id);Assert.Equal(2,Assert.Single(details.SharedWith).Id);Assert.True(details.List.HasShares);
        Assert.True(await store.ShareAsync(id,[],default));Assert.Empty((await store.GetAsync(id,default))!.SharedWith);
        Assert.True(await store.DeleteAsync(id,default));Assert.Null(await store.GetAsync(id,default));
        Assert.False(await store.DeleteAsync(id,default));
        Assert.Equal(0,Assert.Single(await db.QueryAsync<int>("Test.MailingCascades","""
            SELECT (
                SELECT COUNT (*)
                FROM dbo.СпискиРассылкиСотрудники
                WHERE КодСпискаРассылки = @Id) + (
                SELECT COUNT (*)
                FROM dbo.СпискиРассылкиОбщие
                WHERE КодСпискаРассылки = @Id)
            """,new{Id=id},default)));
    }
    [SqlStandFact]
    public async Task SharedAndSubstitutedListsAreVisibleButNeverWritableByRecipient()
    {
        await using var db=await Fixture.CreateAsync();var store=new SqlMailingListStore(db);
        int id=(await store.SaveAsync(null,"DV-ML-foreign",[3],default))!.Value;
        Assert.True(await store.ShareAsync(id,[1],default));
        await db.ExecuteAsync("""
            UPDATE dbo.СпискиРассылки SET КодСотрудника = 2
            WHERE КодСпискаРассылки = @Id
            """,new{Id=id});
        var details=await store.GetAsync(id,default);Assert.NotNull(details);Assert.False(details.List.CanEdit);Assert.Empty(details.SharedWith);
        Assert.Null(await store.SaveAsync(id,"DV-ML-forged",[1],default));Assert.False(await store.ShareAsync(id,[3],default));Assert.False(await store.DeleteAsync(id,default));
        await db.ExecuteAsync("""
            DELETE dbo.СпискиРассылкиОбщие
            WHERE КодСпискаРассылки = @Id
            """,new{Id=id});Assert.Null(await store.GetAsync(id,default));
        await db.GrantAsync(0);Assert.NotNull(await store.GetAsync(id,default));
        Assert.Null(await store.SaveAsync(id,"DV-ML-substituted",[1],default));Assert.False(await store.ShareAsync(id,[],default));Assert.False(await store.DeleteAsync(id,default));
    }
    [SqlStandFact]
    public async Task PagingDirectoryEligibilityAndInactiveSavedMembersPreserveLegacyContract()
    {
        await using var db=await Fixture.CreateAsync();var store=new SqlMailingListStore(db);
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET AccountDisabled = 0
            WHERE КодСотрудника IN (1, 2);
            UPDATE Инвентаризация.dbo.Сотрудники SET AccountDisabled = NULL
            WHERE КодСотрудника = 3;
            """);
        var first=await store.SearchEmployeesAsync("",new(0,1),default);Assert.True(first.HasMore);Assert.Single(first.Items);
        var second=await store.SearchEmployeesAsync("",new(1,1),default);Assert.False(second.HasMore);Assert.NotEqual(first.Items[0].Id,Assert.Single(second.Items).Id);
        Assert.Empty((await store.SearchEmployeesAsync("doesnotexist",new(),default)).Items);
        int a=(await store.SaveAsync(null,"DV-ML-a",[3],default))!.Value;
        int b=(await store.SaveAsync(null,"DV-ML-b",[2],default))!.Value;
        Assert.Equal(3,Assert.Single((await store.GetAsync(a,default))!.Members).Id);
        var lists=await store.ListAsync(new(0,1),false,default);Assert.True(lists.HasMore);
        Assert.NotEqual(lists.Items[0].Id,Assert.Single((await store.ListAsync(new(1,1),false,default)).Items).Id);
        Assert.Contains((await store.ListAsync(new(),true,default)).Items,x=>x.Id==b);
    }
    /// <summary>Injects failure after real DML but before the production executor commits; no stored object is altered.</summary>
    private sealed class AfterWrite(ITransactionalDatabaseExecutor inner,string suffix):ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)=>inner.QueryAsync<T>(name,sql,parameters,token,type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)=>inner.WriteAsync<T>(name,sql+"\n"+suffix,parameters,token,type);
    }
}
