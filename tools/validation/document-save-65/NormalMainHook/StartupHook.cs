using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

// .NET startup-hook entry point: no Application, Dispatcher or product service is constructed here.
public static class StartupHook
{
    public static void Initialize()
    {
        string path=Environment.GetEnvironmentVariable("DOCVIEW_QA_NORMALMAIN_MANIFEST")??"";
        // This hook belongs only to the explicitly launched Main process, never its .NET worker children.
        Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS",null);
        Environment.SetEnvironmentVariable("DOCVIEW_QA_NORMALMAIN_MANIFEST",null);
        _=ObserveAsync(path);
    }
    private static async Task ObserveAsync(string path)
    {
        HookManifest? manifest = null;
        try
        {
            manifest = HookManifest.Read(path);
            Directory.CreateDirectory(manifest.ReceiptDirectory);
            File.WriteAllText(Path.Combine(manifest.ReceiptDirectory,"hook-loaded.json"),JsonSerializer.Serialize(new{ProcessId=Environment.ProcessId,NormalProgramMain=true,FillFieldsOnly=true,AutoSave=false,MainNavigationBy="RootCUA",Source=manifest.InputPath},HookManifest.Json));
            using var startup = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            while (Application.Current is null) await Task.Delay(50,startup.Token);
            var application = Application.Current;
            var operation = application.Dispatcher.InvokeAsync(() => manifest.EntryRoute switch { "SavePart"=>new SavePartFieldDriver(manifest).RunAsync(), "SaveFragment"=>new SaveFragmentFieldDriver(manifest).RunAsync(), _=>new MainFieldDriver(manifest).RunAsync() });
            await (await operation);
        }
        catch(Exception error)
        {
            if(manifest is not null)File.WriteAllText(Path.Combine(manifest.ReceiptDirectory,"hook-failure.json"),JsonSerializer.Serialize(new{FailureType=error.GetType().Name,Failure=error.Message,ProcessId=Environment.ProcessId,AutoSave=false,SaveInvokedByHook=false},HookManifest.Json));
        }
    }
}

internal sealed record HookManifest
{
    public int SchemaVersion {get;init;}
    public bool ReadonlyGuard {get;init;}
    public bool FillFieldsOnly {get;init;}
    public bool AutoSave {get;init;}
    public string EntryRoute {get;init;}="Scanner"; public bool ScenarioCancelBeforeSubmit {get;init;}
    public string ApplicationDirectory {get;init;}="";
    public string ExpectedWpfSha256 {get;init;}="";
    public string InputPath {get;init;}="";
    public string InputSha256 {get;init;}="";
    public string CaseName {get;init;}="";
    public string ReceiptDirectory {get;init;}="";
    public int ExpectedDocumentCount {get;init;}
    public int ExpectedImageCount {get;init;}
    public int ExpectedVisibleImageCount {get;init;}
    public DateOnly DocumentDate {get;init;}
    [JsonIgnore] public bool IsDiskPdf=>EntryRoute=="DiskPdf";
    [JsonIgnore] public string ExpectedFormat=>IsDiskPdf?"Pdf":"Tiff";
    internal static readonly JsonSerializerOptions Json=new(){WriteIndented=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false};
    internal static HookManifest Read(string path)
    {
        if(!Path.IsPathFullyQualified(path)||new FileInfo(path).Length is <=0 or >16384)throw new InvalidDataException("Bounded absolute QA manifest required.");
        var value=JsonSerializer.Deserialize<HookManifest>(File.ReadAllText(path),Json)??throw new InvalidDataException("Missing QA manifest.");
        static bool Sha(string hash)=>hash.Length==64&&hash.All(char.IsAsciiHexDigit);
        const string nonce="a451f74b90b34470a25e734dcadae609";
        const string external=@"C:\Dev\StandRecovery-2026-10-25\c65-01-gui-a451f74b90b34470a25e734dcadae609\external\";
        string expectedPath=value.EntryRoute switch
        {
            "Scanner"=>@"C:\docView_migration\TestScan\DOCVIEW-TEST-v1-C65-a451f74b90b34470a25e734dcadae609\DOCVIEW-TEST-v1-C65-SCANNER.tif",
            "ExternalFolder"=>external+"DOCVIEW-TEST-v1-C65-EXTERNAL.tif",
            "SaveFragment"=>external+"DOCVIEW-TEST-v1-C65-EXTERNAL.tif",
            "DiskPdf"=>external+"DOCVIEW-TEST-v1-C65-DISK.pdf",
            "SavePart"=>@"C:\docView_migration\TestScan\DOCVIEW-TEST-v1-C65-a451f74b90b34470a25e734dcadae609\DOCVIEW-TEST-v1-C65-SCANNER.tif",
            _=>throw new InvalidDataException("Only explicit Scanner, ExternalFolder, DiskPdf, SavePart or SaveFragment QA routes are allowed.")
        };
        string kind=value.EntryRoute switch{"Scanner"=>"SCANNER","ExternalFolder"=>"EXTERNAL","SavePart"=>"SAVEPART","SaveFragment"=>"SAVEFRAGMENT",_=>"DISK"};
        if(value.EntryRoute=="SaveFragment" && value.ScenarioCancelBeforeSubmit) kind+="-CANCEL";
        string expectedSha=value.IsDiskPdf?"F5F8C352C9099FF6E08D53E4BCF870271C054298B2FC02DDA8135069A536490B":"C105406A8D38A50A998EC4630F7F71D8D12C34E4089171740032F509118D024C";
        if(value.SchemaVersion!=1||!value.ReadonlyGuard||!value.FillFieldsOnly||value.AutoSave||value.ScenarioCancelBeforeSubmit&&value.EntryRoute!="SaveFragment"||value.ExpectedDocumentCount<=0||value.ExpectedImageCount<=0||value.ExpectedVisibleImageCount<=0||
            !Sha(value.ExpectedWpfSha256)||!Sha(value.InputSha256)||value.DocumentDate!=DateOnly.FromDateTime(DateTime.Today)||
            value.CaseName!="DOCVIEW-TEST-v1-C65-"+kind+"-"+nonce||
            !Path.IsPathFullyQualified(value.InputPath)||!File.Exists(value.InputPath)||new FileInfo(value.InputPath).Length is <=0 or >64L*1024*1024||
            !Path.GetFullPath(value.InputPath).Equals(expectedPath,StringComparison.OrdinalIgnoreCase)||!value.InputSha256.Equals(expectedSha,StringComparison.OrdinalIgnoreCase)||
            !Path.IsPathFullyQualified(value.ApplicationDirectory)||!Path.TrimEndingDirectorySeparator(Path.GetFullPath(value.ApplicationDirectory)).Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),StringComparison.OrdinalIgnoreCase)||
            !Path.IsPathFullyQualified(value.ReceiptDirectory)||!Path.GetFullPath(value.ReceiptDirectory).StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||
            Directory.Exists(value.ReceiptDirectory)&&Directory.EnumerateFileSystemEntries(value.ReceiptDirectory).Any(entry=>Path.GetFileName(entry)!="owned-process.json"))
            throw new InvalidDataException("QA hook permits exact route/path/hash/case, read guards and field fill only; AutoSave must be false.");
        return value;
    }
}
