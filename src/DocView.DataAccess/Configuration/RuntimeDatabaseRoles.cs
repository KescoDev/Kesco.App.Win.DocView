using System.Data;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

/// <summary>Composition-owned legacy roles. Optional databases are resolved only by their actual consumer.</summary>
public sealed class RuntimeDatabaseRoles
{
    /// <summary>Document operations, with the original workstation discovery.</summary>
    public SqlDatabaseExecutor Documents { get; }
    /// <summary>Corporate language and employee directory; no Documents workstation side effect.</summary>
    public SqlDatabaseExecutor Users { get; }
    /// <summary>Fax-recipient role; never a fallback for document-linked persons.</summary>
    public IDatabaseExecutor Persons { get; }
    /// <summary>Accounting directory; an unavailable optional role does not block startup.</summary>
    public IDatabaseExecutor Accounting { get; }
    private RuntimeDatabaseRoles(ILogger<SqlDatabaseExecutor> logger, ISqlDiagnosticPublisher diagnostics, ILegacyDatabaseConfigurationSource? source, IManagementDiagnostics? management)
    {
        SqlDatabaseExecutor Resolve(LegacyDatabaseRole role) => LegacyDatabaseConnections.Resolve(role, source).CreateExecutor(logger, diagnostics: diagnostics, management: management);
        Documents = Resolve(LegacyDatabaseRole.Documents); Users = Resolve(LegacyDatabaseRole.Users);
        Persons = new DeferredRole(() => Resolve(LegacyDatabaseRole.Persons));
        Accounting = new DeferredRole(() => Resolve(LegacyDatabaseRole.Accounting));
    }
    /// <summary>Creates no SQL connections. Resolves required keys independently; optional keys never affect unrelated consumers.</summary>
    public static RuntimeDatabaseRoles Create(ILogger<SqlDatabaseExecutor> logger, ISqlDiagnosticPublisher diagnostics,
        ILegacyDatabaseConfigurationSource? source = null, IManagementDiagnostics? management = null) => new(logger, diagnostics, source, management);
    private sealed class DeferredRole(Func<SqlDatabaseExecutor> resolve) : IDatabaseExecutor
    {
        private readonly Lazy<SqlDatabaseExecutor> executor = new(resolve);
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        { cancellationToken.ThrowIfCancellationRequested(); return executor.Value.QueryAsync<T>(operationName, sql, parameters, cancellationToken, commandType); }
    }
}
