using Microsoft.Data.SqlClient;

namespace DocView.DataAccess;

/// <summary>Builds the local stand executor without exposing connection strings to WPF or business code.</summary>
public static class SqlStandConfiguration
{
    /// <summary>Creates the optional, separately configured accounting directory connection using Windows identity.</summary>
    /// <remarks>No server/database is inferred from the document connection. Null means the directory is unavailable.
    /// Composition owns this immutable executor; every read owns its connection. Configuration is never logged.</remarks>
    public static SqlDatabaseExecutor? CreateAccountingExecutor(Microsoft.Extensions.Logging.ILogger<SqlDatabaseExecutor> logger)
    {
        string? Read(string name) => Environment.GetEnvironmentVariable(name)
            ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        string? server = Read("DOCVIEW_ACCOUNTING_SQL_SERVER"), catalog = Read("DOCVIEW_ACCOUNTING_SQL_DATABASE");
        if (string.IsNullOrWhiteSpace(server) && string.IsNullOrWhiteSpace(catalog)) return null;
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(catalog))
            throw new InvalidOperationException("Both accounting SQL server and database must be configured.");
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = catalog,
            IntegratedSecurity = true,
            ConnectTimeout = 5,
            CommandTimeout = 25,
            ApplicationName = "DocView.Accounting",
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = server.Equals("localhost", StringComparison.OrdinalIgnoreCase) || server is "." or "(local)",
            MultipleActiveResultSets = false,
            ConnectRetryCount = 0
        };
        return new SqlDatabaseExecutor(builder.ConnectionString, logger);
    }

    /// <summary>Reads existing environment configuration; defaults to Windows login and explicit local-server certificate trust.</summary>
    /// <remarks>SQL password login requires DOCVIEW_SQL_AUTH=SqlPassword. No automatic authentication fallback occurs.</remarks>
    public static SqlDatabaseExecutor CreateExecutor(Microsoft.Extensions.Logging.ILogger<SqlDatabaseExecutor> logger)
        => new(CreateConnectionString(), logger, resolveLegacyWorkstation: true);

    /// <summary>Creates the deployment metadata probe without invoking legacy GetIP/TestConnection.</summary>
    /// <remarks>Only deployment uses this boundary. It does not establish product workstation identity or
    /// replace ordinary product execution. Metadata SQL must be read-only; no settings initializer is called.</remarks>
    public static SqlDatabaseExecutor CreateReadOnlyProbeExecutor(Microsoft.Extensions.Logging.ILogger<SqlDatabaseExecutor> logger)
        => new(CreateConnectionString(), logger, commandTimeoutSeconds: 5, resolveLegacyWorkstation: false);

    private static string CreateConnectionString()
    {
        string? Read(string name) => Environment.GetEnvironmentVariable(name)
            ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        var server = Read("DOCVIEW_SQL_SERVER") ?? "localhost";
        var local = server.Equals("localhost", StringComparison.OrdinalIgnoreCase) || server is "." or "(local)";
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = "Документы",
            IntegratedSecurity = true,
            ConnectTimeout = 5,
            CommandTimeout = 25,
            ApplicationName = "DocView",
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = local,
            MultipleActiveResultSets = false,
            ConnectRetryCount = 0
        };
        var authentication = Read("DOCVIEW_SQL_AUTH") ?? "Windows";
        if (authentication.Equals("SqlPassword", StringComparison.OrdinalIgnoreCase))
        {
            builder.IntegratedSecurity = false;
            builder.UserID = Read("DOCVIEW_SQL_USER") ?? throw new InvalidOperationException("SQL username is not configured.");
            builder.Password = Read("DOCVIEW_SQL_PASSWORD") ?? throw new InvalidOperationException("SQL password is not configured.");
        }
        else if (!authentication.Equals("Windows", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unsupported database authentication mode.");
        return builder.ConnectionString;
    }
}
