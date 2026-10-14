using System.Security;
using System.Text.Json;
using DocView.Browser.LegacyHost;

string output = Path.GetFullPath(args.Single());
Directory.CreateDirectory(output);
Environment.SetEnvironmentVariable("DOCVIEW_LOG_DIRECTORY", output);
AppDomain.CurrentDomain.FirstChanceException += LegacySecurityObservation60.OnFirstChance;
try
{
    try { throw new InvalidOperationException("Unrelated handled exception"); }
    catch (InvalidOperationException) { }
    for (int index = 0; index < 10; index++)
    {
        try { ThrowHandledSecurityFailure(); }
        catch (SecurityException) { }
    }
}
finally { AppDomain.CurrentDomain.FirstChanceException -= LegacySecurityObservation60.OnFirstChance; }
var files = Directory.GetFiles(output, "*.json", SearchOption.AllDirectories);
if (files.Length != 1) throw new InvalidOperationException("Expected exactly one bounded security observation.");
using var record = JsonDocument.Parse(File.ReadAllText(files[0]));
var root = record.RootElement;
if (root.GetProperty("Stage").GetString() != "FirstChanceSecurityObserved_NotNecessarilyFatal"
    || !root.GetProperty("ObservationStack").GetString()!.Contains(nameof(ThrowHandledSecurityFailure))
    || root.GetProperty("Chain")[0].GetProperty("HResult").GetString() != "8013150A")
    throw new InvalidOperationException("First-chance observation lacks classification, throw-site stack or HRESULT.");
Console.WriteLine("PASS: caught security exception observed with throw-site stack; unrelated exceptions ignored; ten failures bounded to one record. Synthetic diagnostic validation only.");

static void ThrowHandledSecurityFailure() => throw new SecurityException("Synthetic handled security failure");
