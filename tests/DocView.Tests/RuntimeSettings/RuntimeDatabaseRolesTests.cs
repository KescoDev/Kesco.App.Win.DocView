using DocView.Application;
using DocView.DataAccess;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.RuntimeSettings;

public sealed class RuntimeDatabaseRolesTests
{
    [Fact]
    public async Task RequiredRolesResolveIndependentlyAndUnavailableOptionalRolesDoNotBlockComposition()
    {
        var source = new Sources();
        using var diagnostics = new SqlDiagnosticSession(_ => { }, value => value);
        var roles = RuntimeDatabaseRoles.Create(NullLogger<SqlDatabaseExecutor>.Instance, diagnostics, source);
        Assert.Equal(new[] { "DS_doc", "DS_user" }, source.Reads);
        Assert.NotSame(roles.Documents, roles.Users);
        Assert.DoesNotContain("DS_buh", source.Reads); Assert.DoesNotContain("DS_person", source.Reads);
        var error = await Assert.ThrowsAsync<DatabaseConfigurationException>(() => roles.Accounting.QueryAsync<int>("Accounting.Read", "SELECT 1", null, default));
        Assert.Equal("DS_buh", error.Key); Assert.Equal("Missing", error.Code);
        await Assert.ThrowsAsync<DatabaseConfigurationException>(() => roles.Persons.QueryAsync<int>("Persons.Read", "SELECT 1", null, default));
        Assert.Equal(new[] { "DS_doc", "DS_user", "DS_buh", "DS_person" }, source.Reads);
    }
    [Fact]
    public async Task InvalidOptionalRoleIsRefusedAtItsConsumerWithoutDocumentFallbackOrEnvironmentRead()
    {
        var source = new Sources { InvalidAccounting = true };
        using var diagnostics = new SqlDiagnosticSession(_ => { }, value => value);
        var roles = RuntimeDatabaseRoles.Create(NullLogger<SqlDatabaseExecutor>.Instance, diagnostics, source);
        var error = await Assert.ThrowsAsync<DatabaseConfigurationException>(() => roles.Accounting.QueryAsync<int>("Accounting.Read", "SELECT 1", null, default));
        Assert.Equal("DS_buh", error.Key); Assert.Equal("RegistryTypeInvalid", error.Code);
        Assert.Empty(source.EnvironmentReads);
        using var stopped = new CancellationTokenSource(); stopped.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => roles.Persons.QueryAsync<int>("Persons.Read", "SELECT 1", null, stopped.Token));
        Assert.DoesNotContain("DS_person", source.Reads);
    }
    private sealed class Sources : ILegacyDatabaseConfigurationSource
    {
        internal bool InvalidAccounting;
        internal List<string> Reads = [], EnvironmentReads = [];
        public (bool Exists, object? Value) ReadRegistry(string key)
        {
            Reads.Add(key);
            return key switch
            {
                "DS_doc" => (true, "Server=documents.example;Database=Documents;Integrated Security=true"),
                "DS_user" => (true, "Server=users.example;Database=Users;Integrated Security=true"),
                "DS_buh" when InvalidAccounting => (true, 9),
                _ => (false, null)
            };
        }
        public string? ReadEnvironment(string key) { EnvironmentReads.Add(key); return null; }
    }
}
