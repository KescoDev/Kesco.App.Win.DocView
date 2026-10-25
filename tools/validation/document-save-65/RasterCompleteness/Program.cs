using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

if(args.Length!=5)throw new ArgumentException("Native worker, exact worker SHA, source, fresh output, original85 inventory required.");
string worker=Path.GetFullPath(args[0]),workerSha=args[1],source=Path.GetFullPath(args[2]),output=Path.GetFullPath(args[3]),inventory=Path.GetFullPath(args[4]);
const string root=@"C:\Dev\corpus\Files";
var allowed=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
 ["00011538.TIF"]="2A65A85B18459186DB05FE3B324BB3983F92E21BD9881829179DA7FED247D8F7",
 ["00011555.TIF"]="6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA",
 [@"tiff_problem\00006328.TIF"]="9B39CAE635449CEEDEB50DC32F8F2957DC8648B0C4B6884A6D2FFA197174535A",
 [@"tiff_problem\00006795.TIF"]="7F541F5276E6543B4316325523B647479B001D1C5CBECA3E15E4C0489CF5F07E",
 [@"tiff_problem\00010383.TIF"]="E6B3CBD2D248F278E81B2F75EE76878707E3CF422C942BB2DD6139A8EDC389BD",
 [@"tiff_problem\00006197.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063",
 [@"tiff_problem\00006198.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063",
 [@"tiff_problem\00006200.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063",
 [@"tiff_problem\00006201.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063"};
string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
string relative=Path.GetRelativePath(root,source);
if(!allowed.TryGetValue(relative,out var sha)||!source.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)||
 !output.StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||Directory.Exists(output)||
 !worker.Equals(@"C:\Dev\StandRecovery-2026-10-25\c65-01-gui-a451f74b90b34470a25e734dcadae609\hybrid-app\ImagingWorker\DocView.Imaging.Worker.exe",StringComparison.OrdinalIgnoreCase)||workerSha.Length!=64||Hash(worker)!=workerSha)
 throw new InvalidDataException("Exact allowlisted source, pinned Native worker and fresh owned QA output required.");
var binding=new Dictionary<string,string>{["DocView.Imaging.Worker.exe"]="991CAF7F27D37B9F3E028CB39CFA510630E27217582716241AE8423E20A7E2CF",
 ["DocView.Imaging.Worker.dll"]="92925699E26BB93C11071908D6B408D6A05805FFAC4827163A9FB476E6214757",
 ["DocView.Imaging.dll"]="DCFD23F10BD03FC65AAB37DDB3D019BF6EAF0F859E661C485E99FE31C2F7D9E5",
 ["DocView.Imaging.Contracts.dll"]="BEECC8E72DBD159CA3AB1A28C460BC403977F9F7903F24AF7AE516A8D0FECDF0",
 ["DocView.Tiff.Native.dll"]="2FCEF89A06E44C400BD9E7B8BD7A9CBE36AEABE8FDC35481DB6C28C387D6DBAF"};
void VerifyBinding(){foreach(var file in binding)if(Hash(Path.Combine(Path.GetDirectoryName(worker)!,file.Key))!=file.Value)throw new InvalidDataException("Frozen baseline worker binding changed.");}
VerifyBinding();
string native=Assembly.LoadFile(Path.Combine(Path.GetDirectoryName(worker)!,"DocView.Imaging.dll")).GetCustomAttributes<AssemblyMetadataAttribute>().Single(v=>v.Key=="DocViewTiffBackend").Value!;
if(native!="Native")throw new InvalidDataException("Frozen Native backend attribute required.");
using var pinned=JsonDocument.Parse(File.ReadAllText(inventory));
if(pinned.RootElement.GetProperty("Root").GetString()!=root||pinned.RootElement.GetProperty("Files").GetArrayLength()!=85)throw new InvalidDataException("Original85 inventory required.");
var item=pinned.RootElement.GetProperty("Files").EnumerateArray().Single(v=>v.GetProperty("RelativePath").GetString()!.Equals(relative,StringComparison.OrdinalIgnoreCase));
long bytes=item.GetProperty("Bytes").GetInt64();
if(item.GetProperty("Sha256").GetString()!=sha||bytes is <=0 or >50L*1024*1024||new FileInfo(source).Length!=bytes||Hash(source)!=sha)throw new InvalidDataException("Source pin mismatch.");
Directory.CreateDirectory(output);
using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(60));using var stop=new CancellationTokenSource();
var memory=new AdditionalMemory();bool memoryExceeded=false;
var sample=Task.Run(async()=>{while(!stop.IsCancellationRequested){memory.Sample();if(memory.PeakWorking>2048L*1024*1024){memoryExceeded=true;await deadline.CancelAsync();}try{await Task.Delay(250,stop.Token);}catch(OperationCanceledException){}}});
var watch=Stopwatch.StartNew();var diagnostics=new RasterDiagnostics();var frames=new List<object>();var facts=new List<object>();Exception? failure=null;string stage="RawIfd";
object preparation=new{Outcome="NotExamined"};
string workspace=Path.Combine(output,"work");
try
{
 facts.Add(RawIfd.Inspect(source));
 await using(var provider=new ProcessEditingArtifactProvider(workspace,worker,new NoArchive(),diagnostics,1251))
 {
  stage="Import";using var registration=provider.RegisterImport(source);await using var input=await provider.OpenImportAsync(registration.Selection,deadline.Token);
  if(input.Bytes!=bytes||input.Sha256!=sha||input.PreferredOutput!=EditingOutputFormat.Tiff)throw new InvalidDataException("Actual immutable import mismatch.");
  int selected=input.NativePages.Length-1;
  var page=new EditingPage(Guid.NewGuid(),input.Id,selected,input.NativePages[selected],new(0),input.NativePages[selected].Bounds);
  facts.Add(new{Stage="ImportedSelectedLastPage",Pages=input.NativePages.Length,SelectedPageIndex=selected,Geometry=input.NativePages[selected]});
  foreach(var purpose in new[]{PageRenderPurpose.Page,PageRenderPurpose.Thumbnail})
  {
   stage="Render"+purpose;int before=diagnostics.Count;
   try
   {
    var frame=purpose==PageRenderPurpose.Page?await provider.RenderAsync(input,page,null,new(),1024,1024,deadline.Token):await provider.RenderThumbnailAsync(input,page,1024,1024,deadline.Token);
    if(frame.Width>1024||frame.Height>1024||frame.Purpose!=purpose)throw new InvalidDataException("Bounded/purpose acknowledgement mismatch.");
    frames.Add(new{RequestedPurpose=purpose.ToString(),Outcome="Examined",frame.HasMissingRasterBlocks,frame.SourceGeometry,frame.Width,frame.Height,frame.PageCount,
     ActualPurpose=frame.Purpose.ToString(),PixelSha256=Convert.ToHexString(SHA256.HashData(frame.Pixels)),Diagnostics=diagnostics.Since(before)});
   }
   catch(Exception error)when(error is not OperationCanceledException)
   {frames.Add(new{RequestedPurpose=purpose.ToString(),Outcome="NotExamined",HasMissingRasterBlocks=(bool?)null,SourceGeometry=(object?)null,FailureType=error.GetType().Name,Failure=error.Message,Diagnostics=diagnostics.Since(before)});}
  }
  File.WriteAllText(Path.Combine(output,"before-preparation.json"),JsonSerializer.Serialize(new{Source=relative,sha,bytes,Frames=frames,Facts=facts},new JsonSerializerOptions{WriteIndented=true}));
  stage="OneLastPageQuarterTurnPreparation";int beforePreparation=diagnostics.Count;
  try
  {
   var rotated=page with{Transform=new(1)};var graph=new DocumentEditingSnapshot(0,[rotated],EditingOutputFormat.Tiff,true,false,false,false);
   await using var prepared=await provider.PrepareNativeOutputAsync(graph,[input],deadline.Token);
   preparation=new{Outcome="Prepared",prepared.Bytes,prepared.Sha256,Pages=prepared.NativePages.Length,FullPixelFidelity="NotExamined",Diagnostics=diagnostics.Since(beforePreparation)};
  }
  catch(Exception error)when(error is not OperationCanceledException)
  {preparation=new{Outcome="PreparationFailed",TypedAdmissionRefusal="NotClassified",FailureType=error.GetType().Name,Failure=error.Message,Diagnostics=diagnostics.Since(beforePreparation)};}
 }
 stage="Release";
 if(Directory.Exists(workspace)&&Directory.EnumerateFiles(workspace,"*",SearchOption.AllDirectories).Any(p=>!Path.GetFileName(p).StartsWith(".docview-",StringComparison.Ordinal)))throw new InvalidDataException("Owned private files retained.");
 if(AdditionalMemory.ChildIds().Length!=0)throw new InvalidDataException("Owned worker retained.");
 if(Hash(source)!=sha||new FileInfo(source).Length!=bytes)throw new InvalidDataException("Source changed.");
 VerifyBinding();
}
catch(Exception error){failure=error;}
finally
{
 await stop.CancelAsync();await sample;memory.Sample();
 while(frames.Count<2)frames.Add(new{RequestedPurpose=frames.Count==0?"Page":"Thumbnail",Outcome="NotExamined",HasMissingRasterBlocks=(bool?)null,SourceGeometry=(object?)null,Reason="Earlier phase failed or deadline cancelled before this frame was returned."});
 File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new{DiagnosticCompleted=failure is null&&!memoryExceeded,Source=relative,SourceSha256=sha,FinalSha256=Hash(source),bytes,
  WorkerSha256=workerSha,WorkerBinding=binding,NativeBackendAttribute=native,InventorySha256=Hash(inventory),Frames=frames,Facts=facts,Preparation=preparation,Diagnostics=diagnostics.Since(0),
  FailureStage=failure is null?null:stage,FailureType=failure?.GetType().Name,Failure=failure?.Message,MemoryBudgetExceeded=memoryExceeded,
  DeadlineExceeded=deadline.IsCancellationRequested&&!memoryExceeded,ElapsedMs=watch.ElapsedMilliseconds,Memory=memory.Snapshot(),ActiveOwnedWorkers=AdditionalMemory.ChildIds(),
  SqlCalls=0,ArchiveWrites=0,SourceRepaired=false,CompletenessInferredFromMetadata=false,FullPixelFidelity="NotExamined"},new JsonSerializerOptions{WriteIndented=true}));
}
return failure is null&&!memoryExceeded?0:1;

sealed class NoArchive:IArchiveLocationProvider
{public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context,int documentId,int imageId,CancellationToken token)=>throw new InvalidOperationException("No archive/SQL permitted.");}
sealed class RasterDiagnostics:ILogger<ProcessEditingArtifactProvider>
{
 readonly List<object> values=[];readonly object gate=new();public int Count{get{lock(gate)return values.Count;}}
 public IDisposable? BeginScope<TState>(TState state)where TState:notnull=>null;public bool IsEnabled(LogLevel level)=>true;
 public void Log<TState>(LogLevel level,EventId id,TState state,Exception? error,Func<TState,Exception?,string> formatter)
 {var safe=state is IEnumerable<KeyValuePair<string,object?>> pairs?pairs.Where(p=>p.Key is "IssueCode" or "OutputRefusal" or "HasMissingRasterBlocks" or "ErrorCode" or "FailureCode" or "WarningCode").ToDictionary(p=>p.Key,p=>p.Value?.ToString()):new();
  if(level>=LogLevel.Warning||safe.Count>0)lock(gate)values.Add(new{Level=level.ToString(),EventId=id.Id,EventName=id.Name,ExceptionType=error?.GetType().Name,StableFacts=safe,FormattedMessage="NotCaptured"});}
 public object[] Since(int index){lock(gate)return values.Skip(index).ToArray();}
}
