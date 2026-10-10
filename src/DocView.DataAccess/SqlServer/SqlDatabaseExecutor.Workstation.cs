namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor
{
    /// <summary>Serializes the original connection probe before the first document operation.
    /// Successful discovery is retained for this executor; failed probes can be retried by a later call.
    /// No shared UI initialization wait or unowned background task is introduced.</summary>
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
