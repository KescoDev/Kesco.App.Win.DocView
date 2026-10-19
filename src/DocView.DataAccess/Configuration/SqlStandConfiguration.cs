using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

/// <summary>Совместимые имена фабрик используют единое определение прежних ключей; значений по умолчанию для стенда и домена нет.</summary>
public static class SqlStandConfiguration
{
    /// <summary>Обязательный DS_doc с исходным определением рабочего места.</summary>
    public static SqlDatabaseExecutor CreateExecutor(ILogger<SqlDatabaseExecutor> logger)
        => LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents).CreateExecutor(logger);
    /// <summary>Обязательный DS_doc для потребителя только метаданных, без рабочего TestConnection.</summary>
    public static SqlDatabaseExecutor CreateReadOnlyProbeExecutor(ILogger<SqlDatabaseExecutor> logger)
        => LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents).CreateExecutor(logger, readOnlyMetadataProbe: true);
    /// <summary>Только отсутствие DS_buh отключает необязательную роль; неверная конфигурация вызывает исключение.</summary>
    public static SqlDatabaseExecutor? CreateAccountingExecutor(ILogger<SqlDatabaseExecutor> logger)
    {
        var value = LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Accounting);
        return value.Configured ? value.CreateExecutor(logger) : null;
    }
}
