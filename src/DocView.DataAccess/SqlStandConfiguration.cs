using Microsoft.Data.SqlClient;

namespace DocView.DataAccess;

/// <summary>Builds the local stand executor without exposing connection strings to WPF or business code.</summary>
public static class SqlStandConfiguration
{
    /// <summary>Reads existing environment configuration; defaults to Windows login and explicit local-server certificate trust.</summary>
    /// <remarks>SQL password login requires DOCVIEW_SQL_AUTH=SqlPassword. No automatic authentication fallback occurs.</remarks>
    public static SqlDatabaseExecutor CreateExecutor(Microsoft.Extensions.Logging.ILogger<SqlDatabaseExecutor> logger)
    {
        string? Read(string name) => Environment.GetEnvironmentVariable(name)
            ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        var server = Read("DOCVIEW_SQL_SERVER") ?? "localhost";
        var local = server.Equals("localhost", StringComparison.OrdinalIgnoreCase) || server is "." or "(local)";
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server, InitialCatalog = "Документы", IntegratedSecurity = true,
            ConnectTimeout = 5, CommandTimeout = 25, ApplicationName = "DocView",
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = local, MultipleActiveResultSets = false, ConnectRetryCount = 0
        };
        var authentication = Read("DOCVIEW_SQL_AUTH") ?? "Windows";
        if (authentication.Equals("SqlPassword", StringComparison.OrdinalIgnoreCase))
        {
            builder.IntegratedSecurity = false;
            builder.UserID = Read("DOCVIEW_SQL_USER") ?? throw new InvalidOperationException("SQL username is not configured.");
            builder.Password = Read("DOCVIEW_SQL_PASSWORD") ?? throw new InvalidOperationException("SQL password is not configured.");
        }
        else if (!authentication.Equals("Windows", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unsupported database authentication mode.");
        return new SqlDatabaseExecutor(builder.ConnectionString, logger);
    }
}
