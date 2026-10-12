using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using DocView.Application;

namespace DocView.DataAccess;

/// <summary>Independent legacy connection roles; never inferred from a neighbouring catalogue.</summary>
public enum LegacyDatabaseRole
{
    /// <summary>DS_user.</summary>
    Users,
    /// <summary>DS_doc.</summary>
    Documents,
    /// <summary>DS_person.</summary>
    Persons,
    /// <summary>DS_buh.</summary>
    Accounting
}
/// <summary>Safe provenance without a connection value.</summary>
public enum DatabaseConfigurationSource
{
    /// <summary>Current operator's SOFTWARE Kesco registry value.</summary>
    HKCU,
    /// <summary>Inherited process environment, only after registry absence.</summary>
    Environment,
    /// <summary>Neither source contains this exact key.</summary>
    Missing
}

/// <summary>Read-only ports distinguish missing values from invalid values and access errors.</summary>
public interface ILegacyDatabaseConfigurationSource
{
    /// <summary>Returns absence explicitly; invalid type/access errors are not absence.</summary>
    (bool Exists, object? Value) ReadRegistry(string key);
    /// <summary>Reads only the exact key from the current process.</summary>
    string? ReadEnvironment(string key);
}

/// <summary>Neither the original value nor parser exceptions are retained.</summary>
public sealed class DatabaseConfigurationException(string key, string code) : Exception($"{key}: {code}")
{
    /// <summary>Legacy key, excluding its value.</summary>
    public string Key { get; } = key;
    /// <summary>Stable configuration issue.</summary>
    public string Code { get; } = code;
}

/// <summary>Resolved immutable value; no public serialization or automatic network access.</summary>
public sealed class LegacyDatabaseConnection
{
    private readonly string? connectionString;
    /// <summary>Consumer role.</summary>
    public LegacyDatabaseRole Role { get; }
    /// <summary>Exact legacy parameter name.</summary>
    public string Key => LegacyDatabaseConnections.KeyFor(Role);
    /// <summary>Safe source provenance.</summary>
    public DatabaseConfigurationSource Source { get; }
    /// <summary>False only when both sources lack the key.</summary>
    public bool Configured => Source != DatabaseConfigurationSource.Missing;
    internal LegacyDatabaseConnection(LegacyDatabaseRole role, DatabaseConfigurationSource source, string? value)
    { Role = role; Source = source; connectionString = value; }
    internal string RequiredValue() => connectionString ?? throw new DatabaseConfigurationException(Key, "Missing");
    /// <inheritdoc />
    public override string ToString() => $"{Key}: {Source}";
    /// <summary>No connection is opened. Documents alone uses legacy TestConnection/wsid at product execution.</summary>
    public SqlDatabaseExecutor CreateExecutor(ILogger<SqlDatabaseExecutor> logger, bool readOnlyMetadataProbe = false, ISqlDiagnosticPublisher? diagnostics = null, IManagementDiagnostics? management = null)
    {
        string value = RequiredValue(); var builder = new SqlConnectionStringBuilder(value);
        int timeout = builder.ShouldSerialize("Command Timeout") ? builder.CommandTimeout : DatabaseAwareDeadline.CommandTimeoutSeconds;
        if (timeout is < 1 or > 120) throw new DatabaseConfigurationException(Key, "CommandTimeoutInvalid");
        return new(value, logger, commandTimeoutSeconds: timeout,
            resolveLegacyWorkstation: Role == LegacyDatabaseRole.Documents && !readOnlyMetadataProbe, diagnostics: diagnostics, databaseKey: Key, management: management);
    }
}

/// <summary>Per-key HKCU -> inherited process environment. No aliases, catalogue derivation or network I/O.</summary>
public sealed class LegacyDatabaseConnections
{
    private readonly IReadOnlyDictionary<LegacyDatabaseRole, LegacyDatabaseConnection> values;
    /// <summary>Explicit role lookup; missing roles never substitute Documents.</summary>
    public LegacyDatabaseConnection this[LegacyDatabaseRole role] => values[role];
    private LegacyDatabaseConnections(Dictionary<LegacyDatabaseRole, LegacyDatabaseConnection> values) => this.values = values;
    /// <summary>Authoritative legacy role/key registry.</summary>
    public static string KeyFor(LegacyDatabaseRole role) => role switch
    {
        LegacyDatabaseRole.Users => "DS_user", LegacyDatabaseRole.Documents => "DS_doc",
        LegacyDatabaseRole.Persons => "DS_person", LegacyDatabaseRole.Accounting => "DS_buh",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };
    /// <summary>Resolves all keys independently, without connecting or changing sources.</summary>
    public static LegacyDatabaseConnections Resolve(ILegacyDatabaseConfigurationSource? source = null)
    {
        source ??= new CurrentUserSource();
        var result = new Dictionary<LegacyDatabaseRole, LegacyDatabaseConnection>();
        foreach (var role in Enum.GetValues<LegacyDatabaseRole>()) result.Add(role, Resolve(role, source));
        return new(result);
    }
    /// <summary>Resolves one key; invalid registry values never fall through to environment.</summary>
    public static LegacyDatabaseConnection Resolve(LegacyDatabaseRole role, ILegacyDatabaseConfigurationSource? source = null)
    {
        source ??= new CurrentUserSource(); string key = KeyFor(role);
        (bool Exists, object? Value) registry;
        try { registry = source.ReadRegistry(key); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        { throw new DatabaseConfigurationException(key, "RegistryAccessFailed"); }
        string? value; var origin = DatabaseConfigurationSource.HKCU;
        if (registry.Exists)
        {
            if (registry.Value is not string text) throw new DatabaseConfigurationException(key, "RegistryTypeInvalid");
            value = text;
        }
        else { origin = DatabaseConfigurationSource.Environment; value = source.ReadEnvironment(key); }
        if (value is null) return new(role, DatabaseConfigurationSource.Missing, null);
        if (string.IsNullOrWhiteSpace(value) || value.Length > 16384) throw new DatabaseConfigurationException(key, "ValueInvalid");
        try
        {
            var builder = new SqlConnectionStringBuilder(value);
            if (string.IsNullOrWhiteSpace(builder.DataSource) || string.IsNullOrWhiteSpace(builder.InitialCatalog)) throw new ArgumentException();
            if (!builder.ShouldSerialize("Application Name")) builder.ApplicationName = "DocView";
            if (!builder.ShouldSerialize("TrustServerCertificate")) builder.TrustServerCertificate = true;
            return new(role, origin, builder.ConnectionString);
        }
        catch (ArgumentException) { throw new DatabaseConfigurationException(key, "ConnectionStringInvalid"); }
    }
    internal sealed class CurrentUserSource(string registryPath = @"SOFTWARE\Kesco") : ILegacyDatabaseConfigurationSource
    {
        public (bool Exists, object? Value) ReadRegistry(string key)
        {
            if (!OperatingSystem.IsWindows()) return (false, null);
            using var root = Registry.CurrentUser.OpenSubKey(registryPath, writable: false);
            if (root is null || !root.GetValueNames().Contains(key, StringComparer.OrdinalIgnoreCase)) return (false, null);
            if (root.GetValueKind(key) is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) return (true, root.GetValueKind(key));
            return (true, root.GetValue(key));
        }
        public string? ReadEnvironment(string key) => System.Environment.GetEnvironmentVariable(key);
    }
}
