using System.Data;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

/// <summary>Прежние роли во владении сборки зависимостей. Необязательные базы определяются только фактическим потребителем.</summary>
public sealed class RuntimeDatabaseRoles
{
    /// <summary>Операции документов с исходным определением рабочего места.</summary>
    public SqlDatabaseExecutor Documents { get; }
    /// <summary>Корпоративный язык и справочник сотрудников без побочного определения рабочего места Documents.</summary>
    public SqlDatabaseExecutor Users { get; }
    /// <summary>Роль получателя факса; не запасной источник лиц, связанных с документом.</summary>
    public IDatabaseExecutor Persons { get; }
    /// <summary>Бухгалтерский справочник; недоступность необязательной роли не блокирует запуск.</summary>
    public IDatabaseExecutor Accounting { get; }
    private RuntimeDatabaseRoles(ILogger<SqlDatabaseExecutor> logger, ISqlDiagnosticPublisher diagnostics, ILegacyDatabaseConfigurationSource? source, IManagementDiagnostics? management)
    {
        SqlDatabaseExecutor Resolve(LegacyDatabaseRole role) => LegacyDatabaseConnections.Resolve(role, source).CreateExecutor(logger, diagnostics: diagnostics, management: management);
        Documents = Resolve(LegacyDatabaseRole.Documents); Users = Resolve(LegacyDatabaseRole.Users);
        Persons = new DeferredRole(() => Resolve(LegacyDatabaseRole.Persons));
        Accounting = new DeferredRole(() => Resolve(LegacyDatabaseRole.Accounting));
    }
    /// <summary>Не создаёт соединения SQL. Независимо определяет обязательные ключи; необязательные не влияют на посторонних потребителей.</summary>
    public static RuntimeDatabaseRoles Create(ILogger<SqlDatabaseExecutor> logger, ISqlDiagnosticPublisher diagnostics,
        ILegacyDatabaseConfigurationSource? source = null, IManagementDiagnostics? management = null) => new(logger, diagnostics, source, management);
    private sealed class DeferredRole(Func<SqlDatabaseExecutor> resolve) : IDatabaseExecutor
    {
        private readonly Lazy<SqlDatabaseExecutor> executor = new(resolve);
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters, CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        { cancellationToken.ThrowIfCancellationRequested(); return executor.Value.QueryAsync<T>(operationName, sql, parameters, cancellationToken, commandType); }
    }
}
