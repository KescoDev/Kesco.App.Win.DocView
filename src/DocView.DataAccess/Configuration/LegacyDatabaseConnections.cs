using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using DocView.Application;

namespace DocView.DataAccess;

/// <summary>Независимые прежние роли соединений; не выводятся из соседней базы.</summary>
public enum LegacyDatabaseRole
{
    /// <summary>Подключение DS_user.</summary>
    Users,
    /// <summary>Подключение DS_doc.</summary>
    Documents,
    /// <summary>Подключение DS_person.</summary>
    Persons,
    /// <summary>Подключение DS_buh.</summary>
    Accounting
}
/// <summary>Безопасное происхождение без значения соединения.</summary>
public enum DatabaseConfigurationSource
{
    /// <summary>Значение реестра SOFTWARE Kesco текущего оператора.</summary>
    HKCU,
    /// <summary>Унаследованное окружение процесса, используемое только при отсутствии значения реестра.</summary>
    Environment,
    /// <summary>Оба источника не содержат точного ключа.</summary>
    Missing
}

/// <summary>Интерфейсы чтения различают отсутствие, неверные значения и ошибки доступа.</summary>
public interface ILegacyDatabaseConfigurationSource
{
    /// <summary>Явно возвращает отсутствие; неверный тип и ошибка доступа отсутствием не считаются.</summary>
    (bool Exists, object? Value) ReadRegistry(string key);
    /// <summary>Читает только точный ключ текущего процесса.</summary>
    string? ReadEnvironment(string key);
}

/// <summary>Исходное значение и исключения разбора не удерживаются.</summary>
public sealed class DatabaseConfigurationException(string key, string code) : Exception($"{key}: {code}")
{
    /// <summary>Прежний ключ без его значения.</summary>
    public string Key { get; } = key;
    /// <summary>Постоянная проблема конфигурации.</summary>
    public string Code { get; } = code;
}

/// <summary>Определённое неизменное значение без общедоступной сериализации и автоматического сетевого доступа.</summary>
public sealed class LegacyDatabaseConnection
{
    private readonly string? connectionString;
    /// <summary>Роль потребителя.</summary>
    public LegacyDatabaseRole Role { get; }
    /// <summary>Точное прежнее имя параметра.</summary>
    public string Key => LegacyDatabaseConnections.KeyFor(Role);
    /// <summary>Безопасное происхождение источника.</summary>
    public DatabaseConfigurationSource Source { get; }
    /// <summary>False, только если ключ отсутствует в обоих источниках.</summary>
    public bool Configured => Source != DatabaseConfigurationSource.Missing;
    internal LegacyDatabaseConnection(LegacyDatabaseRole role, DatabaseConfigurationSource source, string? value)
    { Role = role; Source = source; connectionString = value; }
    internal string RequiredValue() => connectionString ?? throw new DatabaseConfigurationException(Key, "Missing");
    /// <inheritdoc />
    public override string ToString() => $"{Key}: {Source}";
    /// <summary>Соединение не открывается. Только база документов использует прежние TestConnection и wsid при рабочем выполнении.</summary>
    public SqlDatabaseExecutor CreateExecutor(ILogger<SqlDatabaseExecutor> logger, bool readOnlyMetadataProbe = false, ISqlDiagnosticPublisher? diagnostics = null, IManagementDiagnostics? management = null)
    {
        string value = RequiredValue(); var builder = new SqlConnectionStringBuilder(value);
        int timeout = builder.ShouldSerialize("Command Timeout") ? builder.CommandTimeout : DatabaseAwareDeadline.CommandTimeoutSeconds;
        if (timeout is < 1 or > 120) throw new DatabaseConfigurationException(Key, "CommandTimeoutInvalid");
        return new(value, logger, commandTimeoutSeconds: timeout,
            resolveLegacyWorkstation: Role == LegacyDatabaseRole.Documents && !readOnlyMetadataProbe, diagnostics: diagnostics, databaseKey: Key, management: management);
    }
}

/// <summary>Для каждого ключа: HKCU, затем унаследованное окружение процесса. Без псевдонимов, вывода базы и сетевого ввода-вывода.</summary>
public sealed class LegacyDatabaseConnections
{
    private readonly IReadOnlyDictionary<LegacyDatabaseRole, LegacyDatabaseConnection> values;
    /// <summary>Явный поиск роли; отсутствующая роль не заменяется Documents.</summary>
    public LegacyDatabaseConnection this[LegacyDatabaseRole role] => values[role];
    private LegacyDatabaseConnections(Dictionary<LegacyDatabaseRole, LegacyDatabaseConnection> values) => this.values = values;
    /// <summary>Достоверный реестр прежних ролей и ключей.</summary>
    public static string KeyFor(LegacyDatabaseRole role) => role switch
    {
        LegacyDatabaseRole.Users => "DS_user", LegacyDatabaseRole.Documents => "DS_doc",
        LegacyDatabaseRole.Persons => "DS_person", LegacyDatabaseRole.Accounting => "DS_buh",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };
    /// <summary>Независимо определяет все ключи без подключения и изменения источников.</summary>
    public static LegacyDatabaseConnections Resolve(ILegacyDatabaseConfigurationSource? source = null)
    {
        source ??= new CurrentUserSource();
        var result = new Dictionary<LegacyDatabaseRole, LegacyDatabaseConnection>();
        foreach (var role in Enum.GetValues<LegacyDatabaseRole>()) result.Add(role, Resolve(role, source));
        return new(result);
    }
    /// <summary>Определяет один ключ; неверное значение реестра не заменяется значением окружения.</summary>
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
