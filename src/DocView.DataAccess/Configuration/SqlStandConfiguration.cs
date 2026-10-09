using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

/// <summary>Compatibility factory names use the single legacy-key resolver; no stand or domain defaults.</summary>
public static class SqlStandConfiguration
{
    /// <summary>Required DS_doc with original workstation discovery.</summary>
    public static SqlDatabaseExecutor CreateExecutor(ILogger<SqlDatabaseExecutor> logger)
        => LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents).CreateExecutor(logger);
    /// <summary>Required DS_doc, metadata-only caller, no product TestConnection.</summary>
    public static SqlDatabaseExecutor CreateReadOnlyProbeExecutor(ILogger<SqlDatabaseExecutor> logger)
        => LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents).CreateExecutor(logger, readOnlyMetadataProbe: true);
    /// <summary>Only absence of DS_buh disables this optional role; invalid configuration throws.</summary>
    public static SqlDatabaseExecutor? CreateAccountingExecutor(ILogger<SqlDatabaseExecutor> logger)
    {
        var value = LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Accounting);
        return value.Configured ? value.CreateExecutor(logger) : null;
    }
}
