using System.Globalization;
using System.Text.Json;
using DocView.DataAccess;
using Microsoft.Extensions.Logging.Abstractions;

// The deployment supervisor supplies one private admission file. No UI, writes, settings
// initializer, GetIP/replication/read marker, sockets/listeners, passwords or arbitrary SQL.
if (args.Length != 2 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1])) return 2;
using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(20));
try
{
    while (!File.Exists(args[0])) await Task.Delay(20, lifetime.Token);
    var input = JsonSerializer.Deserialize<ProbeInput>(await File.ReadAllTextAsync(args[1], lifetime.Token)) ?? throw new InvalidDataException();
    if (input.ArchiveReadFiles is null || input.ArchiveReadFiles.Length > 8 || input.ArchiveReadFiles.Any(path => !Path.IsPathFullyQualified(path))) throw new InvalidDataException();
    // Optional ports retain their own provenance/error without blocking unrelated startup.
    // Accounting is never connected by this metadata-only probe.
    var connections = new Dictionary<LegacyDatabaseRole, LegacyDatabaseConnection>();
    var sources = new List<object>();
    foreach (var role in Enum.GetValues<LegacyDatabaseRole>())
    {
        try
        {
            var connection = LegacyDatabaseConnections.Resolve(role); connections.Add(role, connection);
            sources.Add(new { Key = connection.Key, Source = connection.Source.ToString(), connection.Configured, Error = (string?)null });
        }
        catch (DatabaseConfigurationException error) when (role is LegacyDatabaseRole.Persons or LegacyDatabaseRole.Accounting)
        { sources.Add(new { Key = error.Key, Source = "Invalid", Configured = false, Error = error.Code }); }
    }
    Metadata? result = null;
    int operatorMappings = 0;
    bool? personsReadable = null;
    int major = 0;
    bool requiredPresent = connections[LegacyDatabaseRole.Users].Configured && connections[LegacyDatabaseRole.Documents].Configured;
    bool success = !input.ProbeSql || requiredPresent;
    if (input.ProbeSql && requiredPresent)
    {
    var database = connections[LegacyDatabaseRole.Documents].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true);
    var rows = await database.QueryAsync<Metadata>("Deployment.ReadOnlyMetadata", """
        SELECT
            CONVERT(
                varchar(128),
                SERVERPROPERTY('ProductVersion')
            ) AS Version,
            CASE WHEN DB_NAME() = N'Документы' THEN 1 ELSE 0 END AS DocumentCatalog
        """, null, lifetime.Token);
    result = rows.Single();
    var users = connections[LegacyDatabaseRole.Users].CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true);
    operatorMappings = (await users.QueryAsync<int>("Deployment.UsersOperatorMapping", """
        SELECT COUNT (*)
        FROM Сотрудники
        WHERE SID = SUSER_SID ()
        """, null, lifetime.Token)).Single();
    if (connections.TryGetValue(LegacyDatabaseRole.Persons, out var persons) && persons.Configured)
    {
        try
        {
            var executor = persons.CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance, readOnlyMetadataProbe: true);
            personsReadable = (await executor.QueryAsync<int>("Deployment.PersonsSelectOne", "SELECT 1", null, lifetime.Token)).Single() == 1;
        }
        catch (DatabaseFailureException) { personsReadable = false; }
    }
    major = int.TryParse(result.Version.Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : 0;
    success = result.DocumentCatalog == 1 && operatorMappings == 1;
    }
    var archive = new List<object>();
    for (int index = 0; index < input.ArchiveReadFiles.Length; index++)
    {
        lifetime.Token.ThrowIfCancellationRequested();
        try
        {
            using var file = new FileStream(input.ArchiveReadFiles[index], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            archive.Add(new { Index = index, Readable = true, Code = "ARCHIVE_OPEN_READ_OK" });
        }
        catch (Exception error)
        {
            success = false;
            archive.Add(new { Index = index, Readable = false, Code = error switch
            { FileNotFoundException or DirectoryNotFoundException => "ARCHIVE_MISSING", UnauthorizedAccessException => "ARCHIVE_ACCESS_DENIED", _ => "ARCHIVE_UNAVAILABLE" } });
        }
    }
    lifetime.Token.ThrowIfCancellationRequested();
    Write(new { Success = success, Code = success ? input.ProbeSql ? "READONLY_METADATA_OK" : input.ArchiveReadFiles.Length > 0 ? "READONLY_ARCHIVE_OK" : "PACKAGE_ONLY_OK" :
        result is not null && (result.DocumentCatalog != 1 || operatorMappings != 1)
        ? "OPERATOR_OR_DATABASE_MAPPING_MISSING" : input.ProbeSql && !requiredPresent ? "REQUIRED_DATABASE_KEY_MISSING" : "ARCHIVE_ACCESS_FAILED",
        SqlProbed = input.ProbeSql, Archives = archive, SqlMajorVersion = major, Sql2008R2Verified = false, OrdinaryOperatorVerified = false,
        DatabaseSources = sources, RequiredDatabaseKeysPresent = requiredPresent, OperatorMappings = operatorMappings,
        PersonsReadable = personsReadable, PersonsRequiredForStartup = false, AccountingConnected = false,
        ProviderVersion = typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly.GetName().Version?.ToString(),
        Writes = false, WorkstationContractVerified = false, ProductAcceptance = false });
    return success ? 0 : 4;
}
catch (DatabaseFailureException error)
{ Write(new { Success = false, Code = "SQL_" + error.Kind, Writes = false }); return 5; }
catch (DatabaseConfigurationException error)
{ Write(new { Success = false, Code = error.Code, Key = error.Key, Writes = false }); return 3; }
catch (OperationCanceledException)
{ Write(new { Success = false, Code = "PREFLIGHT_DEADLINE", Writes = false }); return 6; }
catch (Exception error)
{ Write(new { Success = false, Code = "PREFLIGHT_CONFIGURATION_OR_METADATA", FailureType = error.GetType().Name, Writes = false }); return 7; }

static void Write(object value) => Console.WriteLine(JsonSerializer.Serialize(value));
sealed class Metadata
{
    public string Version { get; init; } = "";
    public int DocumentCatalog { get; init; }
}
sealed class ProbeInput
{
    public bool ProbeSql { get; init; }
    public string[] ArchiveReadFiles { get; init; } = [];
}
