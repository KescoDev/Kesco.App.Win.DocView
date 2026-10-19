namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor
{
    /// <summary>Последовательно выполняет исходную проверку соединения перед первой операцией документов. Успешный результат сохраняется у исполнителя; неуспешную проверку может повторить позднейший вызов. Общее ожидание инициализации интерфейса и бесхозная фоновая задача не создаются.</summary>
    private async Task<string> GetConnectionStringAsync(CancellationToken token)
    {
        if (!resolveLegacyWorkstation) return connectionString;
        await workstationGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (resolvedConnectionString is not null) return resolvedConnectionString;
            var result = await DocView.Application.ManagementOperationSpan.RunAsync(management, "Workstation.TestConnection", "ConnectionProbe", () => SqlClientWorkstation.TestConnectionAsync(connectionString, token,
                error => PublishFailure(error, "Workstation.TestConnection", System.Data.CommandType.Text, false,
                    error is OperationCanceledException))).ConfigureAwait(false);
            var value = SqlClientWorkstation.Apply(connectionString, result);
            if (result.Connected) resolvedConnectionString = value;
            return value;
        }
        finally { workstationGate.Release(); }
    }
}
