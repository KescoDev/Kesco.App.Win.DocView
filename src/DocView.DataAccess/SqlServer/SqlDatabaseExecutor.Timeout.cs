using System.Data;
using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor
{
    private void ApplyCommandBudget(IDbCommand command, string operation)
    {
        command.CommandTimeout = commandTimeoutSeconds;
        try
        {
            logger.LogDebug(new EventId(2415, "SqlCommandBudget"),
                "SQL command {CommandId} operation {Operation} database {DatabaseKey} type {CommandType} applied timeout {CommandTimeoutSeconds}; policy {TimeoutPolicy}",
                Guid.NewGuid(), operation, databaseKey, command.CommandType.ToString(), command.CommandTimeout,
                command.CommandTimeout == DocView.Application.DatabaseAwareDeadline.CommandTimeoutSeconds ? "Default120" : "ExplicitOverride");
        }
        catch { /* Диагностика не может изменить выполнение или результат команды. */ }
    }
}
