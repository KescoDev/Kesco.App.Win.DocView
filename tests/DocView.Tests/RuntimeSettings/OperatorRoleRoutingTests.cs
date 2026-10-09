using System.Collections.Immutable;
using System.Data;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;

namespace DocView.Tests.RuntimeSettings;

public sealed class OperatorRoleRoutingTests
{
    [Fact]
    public async Task LanguageAndEmployeeCatalogStayUsersWhileAggregateSettingsStayDocuments()
    {
        var users=new Boundary();var documents=new Boundary();var store=new SqlOperatorLanguageStore(users,documents);
        await store.ReadAsync(default);await store.ReadOptionsAsync(default);await store.SaveAsync("en",default);
        await store.MessagePreferences.ReadAsync(default);await store.FaxPreferences.ReadAsync(default);await store.WorkflowPreferences.ReadAsync(default);
        Assert.All(users.Operations,x=>Assert.StartsWith("OperatorLanguage.",x));Assert.Equal(3,users.Operations.Count);
        Assert.All(documents.Operations,x=>Assert.DoesNotContain("OperatorLanguage",x));Assert.Equal(3,documents.Operations.Count);
        users.Operations.Clear();documents.Operations.Clear();
        await new SqlArchiveReader(documents,users).GetWorkspaceAsync(default);
        Assert.Equal(["Workspace.Employees"],users.Operations);Assert.DoesNotContain("Workspace.Employees",documents.Operations);
    }
    private sealed class Boundary:ITextNonQueryDatabaseExecutor
    {
        internal List<string> Operations=[];
        public Task<DatabaseNonQueryResult> ExecuteTextAsync(string op,string sql,ImmutableArray<DatabaseProcedureParameter> parameters,CancellationToken token)
        {Operations.Add(op);return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(),1,[]));}
        public Task<IReadOnlyList<T>> QueryAsync<T>(string op,string sql,object? parameters,CancellationToken token,CommandType commandType=CommandType.Text)
        {
            Operations.Add(op);
            bool preference=op.Contains("Preferences",StringComparison.Ordinal);
            return Task.FromResult<IReadOnlyList<T>>(preference?[(T)Activator.CreateInstance(typeof(T),true)!]:[]);
        }
    }
}
