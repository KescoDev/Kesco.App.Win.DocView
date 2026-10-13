using System.Diagnostics;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Presentation.Wpf;

if (args.Length != 3 || args[0] is not ("--offline-fixture" or "--resident-fixture")) return 2;
string directory = Path.GetFullPath(args[1]);
if (!directory.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Directory.Exists(directory)) return 2;
string fixture = args[2];
await using var logging = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(directory, "Logs"), QueueCapacity = 4096 });
var environment = new FixtureEnvironment();
await using var host = new ManagementDiagnosticHost(logging, logging.CreateLogger("Proof"), fixture, environment);
if (args[0] == "--resident-fixture")
{
    await host.StartAsync(); host.UiHeartbeat(); host.SetWorkload(0, 0);
    var operation = Guid.NewGuid(); host.PublishOperation(new(operation, null, "OpenDocument", "Captured", OperationOutcome.Active, TimeSpan.Zero));
    var command = new SqlCommandObservation(Guid.NewGuid(), operation, "DS_doc", "ReadSynthetic", "Text", """
        SELECT id
        FROM Synthetic
        WHERE id = @id
        """, true,
        new Dictionary<string, string> { ["@id"] = "Int32" }, OperationOutcome.Active,
        RawCommandText: """
            SELECT 'TERMINAL_SQL_MARKER'
            WHERE @id = 7
            """,
        ParameterValues: new Dictionary<string, string> { ["@id"] = "7" },
        ParameterDirections: new Dictionary<string, string> { ["@id"] = "Input" });
    host.PublishSql(command); host.PublishSql(command with { Outcome = OperationOutcome.Success, ClientDuration = TimeSpan.FromMilliseconds(12), AffectedRows = 1 });
    host.PublishOperation(new(operation, null, "OpenDocument", "Displayed", OperationOutcome.Success, TimeSpan.FromMilliseconds(24), Pages: 1));
}
var interactions = new List<string>();
var writer = new Writer(); var entry = new ManagementConsoleEntryPoint(Path.Combine(directory, "Logs"), new ManagementConnectionEditor(writer), fixture,
    value => { if (interactions.Count < 512) interactions.Add(value); });
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
bool resized = false; string? resizeError = null;
var resize = Environment.GetEnvironmentVariable("DOCVIEW_PROOF_RESIZE") == "1" ? Task.Run(async () =>
{
    await Task.Delay(2000);
    try { Console.SetWindowSize(60, 18); resized = true; }
    catch (Exception error) { resizeError = error.GetType().Name; }
}) : Task.CompletedTask;
int result = await entry.RunAsync(deadline.Token);
await resize;
bool residentReachable = args[0] != "--resident-fixture" || (await new ManagementDiagnosticClient(fixture).ReadAsync(0)).Snapshot.ProcessId == Environment.ProcessId;
File.WriteAllText(Path.Combine(directory, "console-receipt.json"), JsonSerializer.Serialize(new
{ Success = result == 0, ProcessId = Environment.ProcessId, SessionId = Process.GetCurrentProcess().SessionId,
    WpfWindows = System.Windows.Application.Current?.Windows.Count ?? 0, ActualProductionConsole = true, Fixture = fixture,
    RealSql = false, RegistryWrites = false, SimulatedDraftWrites = writer.Writes, Interactions = interactions,
    ResidentStillAvailable = residentReachable, EndedByDeadline = deadline.IsCancellationRequested,
    SimulatedEnvironmentWrites = environment.Writes,
    TerminalWidth = Console.IsOutputRedirected ? 0 : Console.WindowWidth,
    TerminalHeight = Console.IsOutputRedirected ? 0 : Console.WindowHeight,
    ResizedWhileRunning = resized, ResizeError = resizeError }));
return result;

sealed class Writer : IManagementConnectionWriter
{
    private readonly Dictionary<string, object?> values = new();
    internal int Writes;
    public (bool Exists, object? Value) ReadRegistry(string key) => (values.ContainsKey(key), values.GetValueOrDefault(key));
    public string? ReadEnvironment(string key) => key == "DS_doc"
        ? "Server=synthetic.invalid;Database=Synthetic;User ID=fixture;Password=TERMINAL_DRAFT_MARKER" : null;
    public bool TryWrite(string key, bool expectedExists, object? expectedValue, string newValue)
    { var old = ReadRegistry(key); if (old.Exists != expectedExists || !Equals(old.Value, expectedValue)) return false; values[key] = newValue; Writes++; return true; }
}
sealed class FixtureEnvironment : IManagementSessionEnvironment
{
    private readonly Dictionary<string, string?> values = new();
    internal int Writes;
    public string? Read(string key) => values.GetValueOrDefault(key);
    public void Write(string key, string? value) { values[key] = value; Writes++; }
}
