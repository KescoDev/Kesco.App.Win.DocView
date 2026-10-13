using System.Security;
using System.Text;
using System.Text.Json;
using DocView.Browser.LegacyHost;

string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
Environment.SetEnvironmentVariable("DOCVIEW_LOG_DIRECTORY",output);
Run();
var files = Directory.GetFiles(output,"*.json",SearchOption.AllDirectories);
if(files.Length!=1) throw new InvalidOperationException("Expected one durable fatal file");
string json = File.ReadAllText(files[0]);
foreach(string secret in new[]{"supersecret","usertoken","credential"})
    if(json.Contains(secret,StringComparison.Ordinal)) throw new InvalidOperationException("Secret reached fatal evidence");
using var parsed=JsonDocument.Parse(json);
var chain=parsed.RootElement.GetProperty("Chain");
if(chain.GetArrayLength()!=2 || chain[1].GetProperty("HResult").GetString()!="8013150A" || string.IsNullOrEmpty(chain[1].GetProperty("Stack").GetString()))
    throw new InvalidOperationException("Missing inner exception HRESULT or stack");
File.WriteAllText(Path.Combine(output,"proof.txt"),"PASS: durable JSON survives a broken stderr pipe; nested SecurityException includes 8013150A/stack; authentication secrets removed. Synthetic exception only, not production crash reproduction.");
static void Run()
{
    var stderr=Console.Error;
    try
    {
        Console.SetError(new BrokenPipe());
        try { throw new SecurityException("Synthetic https://credential@localhost/form?token=usertoken password=supersecret"); }
        catch(Exception error) { LegacyHostFatal59.Record("SyntheticBrokenPipe",new InvalidOperationException("Outer",error)); }
    }
    finally { Console.SetError(stderr); }
}
sealed class BrokenPipe:TextWriter
{
    public override Encoding Encoding=>Encoding.UTF8;
    public override void WriteLine(string? value)=>throw new IOException("Synthetic pipe closed");
}
