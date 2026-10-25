using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

if(args.Length!=3||args[1] is not("actual" or "authored-good" or "authored-truncated"))throw new ArgumentException("Pinned worker manifest, explicit case, fresh QA output required.");
string manifest=Path.GetFullPath(args[0]),mode=args[1],output=Path.GetFullPath(args[2]);
if(!Path.IsPathFullyQualified(args[0])||new FileInfo(manifest).Length is <=0 or >131072||!output.StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||Directory.Exists(output))throw new InvalidDataException("Fresh owned QA output and bounded absolute worker pin required.");
var pin=JsonSerializer.Deserialize<WorkerPin>(File.ReadAllText(manifest),new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow})!;pin.Validate();
string manifestSha=Hash(manifest);
if(manifestSha!=(pin.ExpectedSafeRefusal?"06A7A0E22509B2B944E0692E4D0A708D5FE90F82B6DE50C0F1BE5EFC5761D60A":"BF039A0254B341BDE82C9DB11BC5245A92C56D650559FE142438B4160BCB5AD4"))throw new InvalidDataException("Exact root-authorized immutable worker manifest required.");
if(pin.ExpectedSafeRefusal&&mode!="authored-good")throw new InvalidDataException("Negative ABI fixture must use the separately proven complete authored input.");
Directory.CreateDirectory(output);string source=mode=="actual"?pin.ActualSource():Fixture.Author(output,mode=="authored-truncated");string sha=Hash(source);
if(mode=="actual"&&sha!="E6B3CBD2D248F278E81B2F75EE76878707E3CF422C942BB2DD6139A8EDC389BD")throw new InvalidDataException("Exact actual grayJPEG fixture required.");
using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(60));using var stop=new CancellationTokenSource();var memory=new AdditionalMemory();bool exceeded=false;var elapsed=Stopwatch.StartNew();
var sampling=Task.Run(async()=>{while(!stop.IsCancellationRequested){memory.Sample();if(memory.PeakWorking>2L*1024*1024*1024){exceeded=true;await deadline.CancelAsync();}try{await Task.Delay(250,stop.Token);}catch(OperationCanceledException){}}});
var checks=new List<string>();var facts=new List<object>();var log=new Diagnostics();Exception? failure=null;bool complete=false;string stage="Import";object preparation=new{Outcome="NotExamined"};
void Check(bool value,string name){if(!value)throw new InvalidDataException(name);checks.Add(name);}
string workspace=Path.Combine(output,"work");
try
{
 deadline.Token.ThrowIfCancellationRequested();
 await using(var provider=new ProcessEditingArtifactProvider(workspace,pin.WorkerPath,new NoArchive(),log,1251))
 {
  using var registration=provider.RegisterImport(source);await using var input=await provider.OpenImportAsync(registration.Selection,deadline.Token);Check(input.Sha256==sha&&input.Bytes==new FileInfo(source).Length,"WorkerImportedExactPinnedSource");
  int selected=input.NativePages.Length-1;var geometry=input.NativePages[selected];var page=new EditingPage(Guid.NewGuid(),input.Id,selected,geometry,new(1),geometry.Bounds);facts.Add(new{SourcePages=input.NativePages.Length,SelectedPage=selected,Geometry=geometry});
  stage="ActualWorkerPreparation";IEditingArtifactLease? prepared=null;int diagnosticsBeforePreparation=log.Snapshot().Length;
  try{prepared=await provider.PrepareNativeOutputAsync(new(0,[page],EditingOutputFormat.Tiff,true,false,false,false),[input],deadline.Token);preparation=new{Outcome="Prepared",ArtifactReturned=true,prepared.Bytes,prepared.Sha256,Pages=prepared.NativePages};}
  catch(Exception error)when(error is not OperationCanceledException){preparation=new{Outcome="PreparationFailed",ArtifactReturned=false,FailureType=error.GetType().Name,Failure=error.Message,StableDiagnostics=log.Snapshot()};}
  bool expectedFailure=mode=="authored-truncated"||pin.ExpectedSafeRefusal;
  Check((prepared is null)==expectedFailure,"ActualWorkerOutcomeMatchesExplicitCase");
  var preparationIssues=log.Snapshot().Skip(diagnosticsBeforePreparation).ToArray();
  if(mode=="authored-truncated")
  {
   Check(preparationIssues.Any(issue=>issue.IssueCode=="PreparationFailed"&&issue.OutputRefusal is null),"ActualWorkerReportedPreparationFailedWithoutUnsupportedProfileRefusal");
   facts.Add(new{Stage="TruncatedFixtureWireOutcome",ObservedPreparationDiagnostics=preparationIssues,ExactStrictStripCauseOnWire="NotIdentified",Claim="Expected preparation-failure signature, not arbitrary import/protocol/unsupported failure"});
  }
  if(prepared is not null)
  {
   await using(prepared)
   {
    Check(prepared.NativePages.Length==1&&prepared.PreferredOutput==EditingOutputFormat.Tiff,"WorkerReturnedOneNativeTiffPage");
    string copy=Path.Combine(output,"private-finished-oracle.tif");stage="HeldSealedOutputCopy";
    {
     const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;var artifact=new DocumentSaveArtifact(prepared.Id,prepared.PreferredOutput,1,prepared.Bytes,prepared.Sha256);
     var borrowing=(Task)typeof(ProcessEditingArtifactProvider).GetMethod("BorrowFinishedSaveArtifactAsync",flags)!.Invoke(provider,[artifact,deadline.Token,null])!;await borrowing;object held=borrowing.GetType().GetProperty("Result")!.GetValue(borrowing)!;
     await using var borrow=(IAsyncDisposable)held;var stream=(FileStream)held.GetType().GetField("stream",flags)!.GetValue(held)!;if(stream.Length!=prepared.Bytes)throw new InvalidDataException("Held output length mismatch.");stream.Position=0;
     await using var target=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous);await stream.CopyToAsync(target,deadline.Token);await target.FlushAsync(deadline.Token);
    }
    Check(Hash(copy)==prepared.Sha256&&new FileInfo(copy).Length==prepared.Bytes,"OwnedFinishedCopyMatchesExactSealedBytesAndSha");
    stage="FullIndependentGraySamples";deadline.Token.ThrowIfCancellationRequested();
    var before=Decode(source,selected,true);var after=Decode(copy,0,false);deadline.Token.ThrowIfCancellationRequested();Check(after.Width==before.Height&&after.Height==before.Width,"PhysicalGrayOutputHasExactRotatedNativeGeometry");
    bool same=true;for(int y=0;y<before.Height&&same;y++)for(int x=0;x<before.Width;x++)if(before.Pixels[y*before.Width+x]!=after.Pixels[x*before.Height+before.Height-1-y]){same=false;break;}
    Check(same,"IndependentFullDecodedGray8SamplesExactlyPreservedByClockwiseRotation");
    using(var tiff=Tiff.Open(copy,"r")!){Check(tiff.GetField(TiffTag.PHOTOMETRIC)[0].ToInt()==1&&tiff.GetField(TiffTag.SAMPLESPERPIXEL)[0].ToInt()==1&&tiff.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt()==8,"PhysicalOutputIsCanonicalGray8");Check(tiff.GetField(TiffTag.XRESOLUTION)[0].ToDouble()==geometry.DpiY&&tiff.GetField(TiffTag.YRESOLUTION)[0].ToDouble()==geometry.DpiX,"IndependentStoredDpiAxesMatchClockwiseRotation");}
    facts.Add(new{Stage=stage,SourceGraySha256=Convert.ToHexString(SHA256.HashData(before.Pixels)),OutputGraySha256=Convert.ToHexString(SHA256.HashData(after.Pixels)),SourceWidth=before.Width,SourceHeight=before.Height,OutputWidth=after.Width,OutputHeight=after.Height,OutputSha256=prepared.Sha256,OutputBytes=prepared.Bytes,JpegStreamIdentity="NotClaimed"});
    stage="OrdinaryWorkerBoundedPreview";var preview=await provider.RenderAsync(prepared,new(Guid.NewGuid(),prepared.Id,0,prepared.NativePages[0],new(0),prepared.NativePages[0].Bounds),null,new(),1024,1024,deadline.Token);
    Check(!preview.HasMissingRasterBlocks,"PreparedWorkerPreviewHasNoMissingRasterBlocks");facts.Add(new{Stage=stage,preview.Width,preview.Height,preview.SourceGeometry,preview.HasMissingRasterBlocks,PixelSha256=Convert.ToHexString(SHA256.HashData(preview.Pixels)),FullNativePixels="IndependentOracleAbove_NotPreview"});
   }
  }
  else if(pin.ExpectedSafeRefusal)Check(preparationIssues.Any(v=>v.OutputRefusal=="TiffSamples"),"MissingStrictExportProducedTypedTiffSamplesRefusal");
 }
 stage="Release";Check(AdditionalMemory.ChildIds().Length==0,"AllOwnedWorkerProcessesReleased");
 Check(!Directory.Exists(workspace)||!Directory.EnumerateFiles(workspace,"*",SearchOption.AllDirectories).Any(p=>!Path.GetFileName(p).StartsWith(".docview-",StringComparison.Ordinal)),"AllPrivateProviderArtifactsReleased");Check(Hash(source)==sha,"OriginalSourceSha256Unchanged");if(mode=="actual")Check(pin.ActualSource()==source,"OwnedSourceProvenanceAndReadonlyCorpusOriginalStillMatch");pin.Validate();Check(Hash(manifest)==manifestSha,"WorkerManifestSha256Unchanged");deadline.Token.ThrowIfCancellationRequested();
}
catch(Exception error){failure=error;}
finally
{
 await stop.CancelAsync();await sampling;string finalSha=Hash(source);int[] active=AdditionalMemory.ChildIds();complete=failure is null&&!exceeded&&!deadline.IsCancellationRequested;
 File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new{DiagnosticCompleted=complete,Case=mode,SourceSha256=sha,FinalSourceSha256=finalSha,WorkerPinSha256=manifestSha,pin.Purpose,pin.ExpectedSafeRefusal,Preparation=preparation,Checks=checks,Facts=facts,StableDiagnostics=log.Snapshot(),FailureStage=failure is null?null:stage,FailureType=failure?.GetType().Name,Failure=failure?.Message,DeadlineExceeded=deadline.IsCancellationRequested&&!exceeded,MemoryExceeded=exceeded,ElapsedMs=elapsed.ElapsedMilliseconds,Memory=memory.Snapshot(),ActiveOwnedWorkers=active,SqlCalls=0,ArchiveWrites=0,ImagingWorkerIpcUsed=true,PrivateFinishedOracleCopyRetained=true},new JsonSerializerOptions{WriteIndented=true}));
}
return complete?0:1;

static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
static (int Width,int Height,byte[] Pixels) Decode(string path,int page,bool normalize)
{using var file=Tiff.Open(path,"r")!;if(!file.SetDirectory((short)page))throw new InvalidDataException("Independent directory.");if(normalize&&!file.SetField(TiffTag.PHOTOMETRIC,Photometric.MINISBLACK))throw new InvalidDataException("Independent gray directory.");int width=file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),height=file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();if((long)width*height>32_000_000)throw new NotSupportedException("Independent32Mpixel limit.");var rgba=new int[checked(width*height)];if(!file.ReadRGBAImageOriented(width,height,rgba,Orientation.TOPLEFT))throw new InvalidDataException("Independent complete decode.");var pixels=new byte[rgba.Length];for(int i=0;i<rgba.Length;i++){if(Tiff.GetR(rgba[i])!=Tiff.GetG(rgba[i])||Tiff.GetR(rgba[i])!=Tiff.GetB(rgba[i]))throw new InvalidDataException("Independent source is not gray.");pixels[i]=(byte)Tiff.GetR(rgba[i]);}return(width,height,pixels);}
sealed class WorkerPin
{
 public int SchemaVersion{get;init;}public string Authorizer{get;init;}="";public string ProductCommit{get;init;}="";public string WorkerPath{get;init;}="";public string Purpose{get;init;}="";public bool ExpectedSafeRefusal{get;init;}public PinEntry[] Pins{get;init;}=[];
 public string? RequiredExport{get;init;}public bool? SqlAllowed{get;init;}public bool? ArchiveWritesAllowed{get;init;}public string? SourceCopyPin{get;init;}public string? SourceCopyPinSha256{get;init;}public string? OldNativeDllSha256{get;init;}
 private Dictionary<string,string> Files=>Pins.ToDictionary(p=>p.Path,p=>p.Sha256);
 public sealed record PinEntry(string Path,string Sha256);
 public void Validate()
 {
  if(SchemaVersion!=1||Authorizer!="RootC65-02"||ProductCommit!="11b1344f"||SqlAllowed!=false||ArchiveWritesAllowed!=false||!Path.IsPathFullyQualified(WorkerPath)||!Path.GetFullPath(WorkerPath).StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(WorkerPath)!="DocView.Imaging.Worker.exe"||Files.Count is <5 or >128||Purpose!=(ExpectedSafeRefusal?"NegativeAbiMismatch":"GrayJpegWorkerIPC")||!ExpectedSafeRefusal&&RequiredExport!="dv_read_encoded_strict")throw new InvalidDataException("Explicit pinned private Native worker required.");
  string root=Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(WorkerPath))!)+Path.DirectorySeparatorChar;
  foreach(var item in Files){string path=Path.GetFullPath(Path.Combine(root,item.Key));if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase)||item.Value.Length!=64||!item.Value.All(char.IsAsciiHexDigit)||!File.Exists(path))throw new InvalidDataException("Worker binding mismatch.");using var stream=File.OpenRead(path);if(Convert.ToHexString(SHA256.HashData(stream))!=item.Value)throw new InvalidDataException("Worker binding digest mismatch.");}
  foreach(string file in new[]{"DocView.Imaging.Worker.exe","DocView.Imaging.Worker.dll","DocView.Imaging.dll","DocView.Imaging.Contracts.dll","DocView.Tiff.Native.dll"})if(!Files.ContainsKey(file))throw new InvalidDataException("Missing required worker pin.");
  if(Assembly.LoadFile(Path.Combine(root,"DocView.Imaging.dll")).GetCustomAttributes<AssemblyMetadataAttribute>().Single(v=>v.Key=="DocViewTiffBackend").Value!="Native")throw new InvalidDataException("Pinned Imaging backend is not Native.");
  string native=Files["DocView.Tiff.Native.dll"],expected=ExpectedSafeRefusal?"2FCEF89A06E44C400BD9E7B8BD7A9CBE36AEABE8FDC35481DB6C28C387D6DBAF":"513A2BA834B9E044F4D3F9D9E665C9B40F0CC21E93541F77DE958257AC14E647";if(native!=expected)throw new InvalidDataException("Explicit strict-export/negative old-ABI pin required.");
  if(ExpectedSafeRefusal&&OldNativeDllSha256!=expected)throw new InvalidDataException("Explicit old-native negative pin required.");
  IntPtr library=NativeLibrary.Load(Path.Combine(root,"DocView.Tiff.Native.dll"));try{bool found=NativeLibrary.TryGetExport(library,"dv_read_encoded_strict",out _);if(found==ExpectedSafeRefusal)throw new InvalidDataException("Strict export presence differs from case.");}finally{NativeLibrary.Free(library);}
 }
 public string ActualSource()
 {
  if(ExpectedSafeRefusal||SourceCopyPin is null||!Path.IsPathFullyQualified(SourceCopyPin)||!SourceCopyPin.StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||SourceCopyPinSha256!="ADC0BC2A3C5AF76E40C36CEDD6B080A4B3505BB73679F405804769D49905406D")throw new InvalidDataException("Exact owned actual source provenance required.");
  using(var stream=File.OpenRead(SourceCopyPin))if(Convert.ToHexString(SHA256.HashData(stream))!=SourceCopyPinSha256)throw new InvalidDataException("Source copy pin changed.");
  using var json=JsonDocument.Parse(File.ReadAllText(SourceCopyPin));var value=json.RootElement;
  string source=value.GetProperty("Source").GetString()!,copy=value.GetProperty("OwnedCopy").GetString()!;
  if(source!=@"C:\Dev\corpus\Files\tiff_problem\00010383.TIF"||!Path.IsPathFullyQualified(copy)||!Path.GetFullPath(copy).StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(copy)!="DOCVIEW-TEST-v1-C65-CAP-GRAYJPEG-10383.tif"||value.GetProperty("Bytes").GetInt64()!=1619007||value.GetProperty("Sha256").GetString()!="E6B3CBD2D248F278E81B2F75EE76878707E3CF422C942BB2DD6139A8EDC389BD"||value.GetProperty("SourceModified").GetBoolean()||value.GetProperty("Sql").GetBoolean()||new FileInfo(copy).Length!=1619007)throw new InvalidDataException("Owned actual source scope mismatch.");
  using(var stream=File.OpenRead(source))if(Convert.ToHexString(SHA256.HashData(stream))!=value.GetProperty("Sha256").GetString())throw new InvalidDataException("Original actual source changed.");
  return copy;
 }
}
sealed class NoArchive:IArchiveLocationProvider{public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context,int documentId,int imageId,CancellationToken token)=>throw new InvalidOperationException("Archive/SQL forbidden.");}
sealed class Diagnostics:ILogger<ProcessEditingArtifactProvider>
{
 public sealed record Issue(string? IssueCode,string? OutputRefusal);readonly List<Issue> issues=[];readonly object gate=new();public IDisposable? BeginScope<TState>(TState state)where TState:notnull=>null;public bool IsEnabled(LogLevel level)=>true;
 public void Log<TState>(LogLevel level,EventId id,TState state,Exception? error,Func<TState,Exception?,string> formatter){if(state is not IEnumerable<KeyValuePair<string,object?>> pairs)return;var v=pairs.Where(p=>p.Key is "IssueCode" or "OutputRefusal").GroupBy(p=>p.Key).ToDictionary(p=>p.Key,p=>p.Last().Value?.ToString());if(v.ContainsKey("IssueCode"))lock(gate)issues.Add(new(v.GetValueOrDefault("IssueCode"),v.GetValueOrDefault("OutputRefusal")));}public Issue[] Snapshot(){lock(gate)return issues.ToArray();}
}
