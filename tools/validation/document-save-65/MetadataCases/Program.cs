using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

if(args.Length!=3)throw new ArgumentException("Exact source, quarterturn0or1, fresh private QA output directory required.");
string source=Path.GetFullPath(args[0]),output=Path.GetFullPath(args[2]);int turns=int.Parse(args[1]);
const string corpus=@"C:\Dev\corpus\Files";
var allowed=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
 ["00011555.TIF"]="6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA",
 ["00011556.TIF"]="B2C4D2E82630E2505C5A2444658CAC42F31AC90C84D8BD9C648AFDD140E9F588",
 [@"tiff_problem\00006328.TIF"]="9B39CAE635449CEEDEB50DC32F8F2957DC8648B0C4B6884A6D2FFA197174535A",
 [@"tiff_problem\00006197.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063",
 [@"tiff_problem\00006198.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063",
 [@"tiff_problem\00006200.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063",
 [@"tiff_problem\00006201.TIF"]="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063"};
string relative=Path.GetRelativePath(corpus,source);
if(!allowed.TryGetValue(relative,out string? sha)||turns is not (0 or 1)||!source.StartsWith(corpus+"\\",StringComparison.OrdinalIgnoreCase)||
 !output.StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||Directory.Exists(output)||new FileInfo(source).Length>50L*1024*1024||Hash(source)!=sha)
 throw new InvalidDataException("Exact pinned bounded local corpus and fresh owned QA output only.");
string backend=typeof(TiffDocumentOutputWriter).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(v=>v.Key=="DocViewTiffBackend").Value!;
if(backend!="Native")throw new InvalidDataException("Native directAPI backend required.");
Directory.CreateDirectory(output);using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(60));using var stop=new CancellationTokenSource();
long peak=0;bool exceeded=false;var sampling=Task.Run(async()=>{while(!stop.IsCancellationRequested){using var process=Process.GetCurrentProcess();peak=Math.Max(peak,process.WorkingSet64);if(peak>2L*1024*1024*1024){exceeded=true;await deadline.CancelAsync();}try{await Task.Delay(100,stop.Token);}catch(OperationCanceledException){}}});
var watch=Stopwatch.StartNew();var checks=new List<string>();var facts=new List<object>();Exception? failure=null;bool completed=false;string stage="SourceInspection";object outcome=new{Outcome="NotExamined"};
void Check(bool condition,string name){if(!condition)throw new InvalidDataException(name);checks.Add(name);}
try
{
 deadline.Token.ThrowIfCancellationRequested();facts.Add(RawIfd.Inspect(source));deadline.Token.ThrowIfCancellationRequested();
 var pages=new List<NativeEditingPage>();string imported=Path.Combine(output,"private-input.tif");
 using(var decoder=new SourcePreparationDecoder())decoder.Prepare(new(source,imported,ExpectedFormat:"TIF"),r=>{if(r.Kind=="Pages")pages.AddRange(r.Pages);});
 deadline.Token.ThrowIfCancellationRequested();
 Check(Hash(imported)==sha,"ImmutableImportedBytesMatchSource");int selected=pages.Count-1;var page=pages[selected];
 facts.Add(new{Stage="ActualImportedSelectedPage",SourcePages=pages.Count,SelectedIndex=selected,Page=page});
 string finished=Path.Combine(output,"private-output.tif");
 var plan=new NativeOutputPlan([new(imported,new FileInfo(imported).Length,pages.Count,sha)],[new(0,page,new(0,0,page.Width,page.Height),turns)],finished,Format:"TIF");
 stage="PrivateNativePreparation";PreparedNativeOutput? prepared=null;string kind="NotExamined";NativeOutputRefusal? refusal=null;
 try{prepared=TiffDocumentOutputWriter.Prepare(plan,deadline.Token);kind="Prepared";outcome=new{Outcome=kind,prepared.Bytes,prepared.Sha256,prepared.PageCount,prepared.OriginalPassthrough,Pages=prepared.Pages};}
 catch(UnsupportedDocumentFeaturesException error){kind="TypedUnsupported";refusal=error.Reason;outcome=new{Outcome=kind,Reason=error.Reason.ToString(),FailureType=error.GetType().Name,ArtifactReturned=false,PrivateOutputExists=File.Exists(finished)};}
 catch(InvalidDataException error){kind="InvalidData";outcome=new{Outcome=kind,FailureType=error.GetType().Name,Failure=error.Message,ArtifactReturned=false,PrivateOutputExists=File.Exists(finished)};}
 Check(kind==(turns==0?"Prepared":relative.EndsWith("00006328.TIF",StringComparison.OrdinalIgnoreCase)?"InvalidData":"TypedUnsupported"),"ExpectedBoundedPreparationOutcomeObserved");
 if(turns==1&&sha=="530637490DBEE14C9626DEF85D4D2F0813EE6E9A7BF1AB37189CAA2BFF7D8063")Check(refusal==NativeOutputRefusal.TiffSamples,"MissingPaletteRemainsTypedTiffSamplesRefusal");
 if(prepared is null)Check(!File.Exists(finished),"RefusalPublishedNoPrivateArtifact");
 if(prepared is not null)
 {
  Check(turns==0,"NoUnexpectedPhysicalTransformAdmission");
  if(prepared.OriginalPassthrough)
  {Check(Hash(finished)==sha,"WholeOriginalOpaquePassthroughByteExact");facts.Add(new{Stage="OpaqueOriginal",PaletteValidity="NotClaimed",IndependentPixelFidelity="NotExamined"});}
  else
  {
   deadline.Token.ThrowIfCancellationRequested();stage="IndependentRawPayloadAndMetadata";var before=RawChunks(source,selected);var after=RawChunks(finished,0);
   Check(before.SequenceEqual(after),"EveryDeclaredCompressedChunkSha256ExactlyPreserved");
   var tagsBefore=ColorTags(source,selected);var tagsAfter=ColorTags(finished,0);
   Check(tagsBefore.SequenceEqual(tagsAfter),"ExactColorInterpretationAndJpegTableTagBytesPreserved");
   facts.Add(new{Stage=stage,SourceCompressedChunkSha256=before,OutputCompressedChunkSha256=after,SourceColorTags=tagsBefore,OutputColorTags=tagsAfter});
   deadline.Token.ThrowIfCancellationRequested();stage="CompleteIndependentAndNativePixels";
   var independentBefore=Decode(source,selected);deadline.Token.ThrowIfCancellationRequested();var independentAfter=Decode(finished,0);deadline.Token.ThrowIfCancellationRequested();
   Check(independentBefore.Width==independentAfter.Width&&independentBefore.Height==independentAfter.Height&&independentBefore.Sha256==independentAfter.Sha256,"FullIndependentNormalizedRgba8SourceOutputPixelsExactlyEqual");
   Check(page.Width<=4096&&page.Height<=4096&&page.Width*page.Height<=4_000_000,"FullNativeOracleFitsUnchangedPageProtocolBudget");
   int nativeWidth=checked((int)page.Width),nativeHeight=checked((int)page.Height);
   using var decoder=new PageDecoder();var frameBefore=decoder.Render(new(source,selected,nativeWidth,nativeHeight,ExpectedPages:pages.Count));deadline.Token.ThrowIfCancellationRequested();var frameAfter=decoder.Render(new(finished,0,nativeWidth,nativeHeight,ExpectedPages:1));deadline.Token.ThrowIfCancellationRequested();
   facts.Add(new{Stage="ActualNativeFrameGeometry",RequestedWidth=nativeWidth,RequestedHeight=nativeHeight,SourceWidth=frameBefore.Width,SourceHeight=frameBefore.Height,OutputWidth=frameAfter.Width,OutputHeight=frameAfter.Height});
   Check(!frameBefore.HasMissingRasterBlocks&&!frameAfter.HasMissingRasterBlocks,"BothActualNativeFramesHaveNoMissingRasterBlocks");
   Check(frameBefore.Width==independentBefore.Width&&frameBefore.Height==independentBefore.Height&&frameAfter.Width==independentAfter.Width&&frameAfter.Height==independentAfter.Height,"BothNativeFramesCoverCompleteSelectedGeometryWithoutPreviewDownsampling");
   Check(frameBefore.Width==frameAfter.Width&&frameBefore.Height==frameAfter.Height&&frameBefore.Pixels.SequenceEqual(frameAfter.Pixels),"FullNativeBgra8SourceOutputPixelsExactlyEqual");
   facts.Add(new{Stage=stage,IndependentSource=new{independentBefore.Width,independentBefore.Height,independentBefore.Sha256},IndependentOutput=new{independentAfter.Width,independentAfter.Height,independentAfter.Sha256},NativeSourceSha256=Convert.ToHexString(SHA256.HashData(frameBefore.Pixels)),NativeOutputSha256=Convert.ToHexString(SHA256.HashData(frameAfter.Pixels)),frameBefore.Width,frameBefore.Height,CrossConsumerPixelEquality="NotClaimedDifferentRGBA_BGRARepresentations"});
  }
 }
 Check(Hash(source)==sha,"OriginalSourceSha256Unchanged");deadline.Token.ThrowIfCancellationRequested();
}
catch(Exception error){failure=error;}
finally
{
 await stop.CancelAsync();await sampling;
 string finalSha=Hash(source);completed=failure is null&&!exceeded&&!deadline.IsCancellationRequested;
 File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new{DiagnosticCompleted=completed,Source=relative,SourceSha256=sha,FinalSourceSha256=finalSha,QuarterTurns=turns,
  Backend=backend,ImagingSha256=Hash(typeof(TiffDocumentOutputWriter).Assembly.Location),Preparation=outcome,Checks=checks,Facts=facts,FailureStage=failure is null?null:stage,FailureType=failure?.GetType().Name,Failure=failure?.Message,
  PeakWorkingSetBytes=peak,MemoryExceeded=exceeded,DeadlineExceeded=deadline.IsCancellationRequested&&!exceeded,ElapsedMs=watch.ElapsedMilliseconds,SqlCalls=0,ArchiveWrites=0,WorkerStarted=false,PrivateOutputsRetained=true,PrivateSourceIsCopyOfAlreadyLocalFile=true},new JsonSerializerOptions{WriteIndented=true}));
}
return completed?0:1;

static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
static (int Width,int Height,string Sha256) Decode(string path,int page)
{using var image=Tiff.Open(path,"r")!;if(!image.SetDirectory((short)page))throw new InvalidDataException("Independent selected directory refused.");int width=image.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),height=image.GetField(TiffTag.IMAGELENGTH)[0].ToInt();if((long)width*height>4_000_000)throw new NotSupportedException("Independent fullpixel oracle cap4M.");var pixels=new int[checked(width*height)];if(!image.ReadRGBAImageOriented(width,height,pixels,Orientation.TOPLEFT))throw new InvalidDataException("Independent complete pixels refused.");return(width,height,Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pixels.AsSpan()))));}
static (byte[] Bytes,Dictionary<ushort,(ushort Type,uint Count,int Position,int Bytes)> Tags) ReadDirectory(string path,int page)
{
 byte[] b=File.ReadAllBytes(path);if(b[0]!=73||b[1]!=73||U16(b,2)!=42)throw new NotSupportedException("Exact bounded classic-little-endian QA corpus only.");int offset=checked((int)U32(b,4));for(int i=0;i<page;i++)offset=checked((int)U32(b,offset+2+12*U16(b,offset)));
 int count=U16(b,offset);if(count>512)throw new InvalidDataException("Bounded IFD count.");var result=new Dictionary<ushort,(ushort,uint,int,int)>();
 for(int i=0;i<count;i++){int e=offset+2+i*12;ushort tag=U16(b,e),type=U16(b,e+2);uint amount=U32(b,e+4);int size=type switch{1 or 2 or 6 or 7=>1,3 or 8=>2,4 or 9 or 11=>4,5 or 10 or 12=>8,_=>throw new NotSupportedException()};int bytes=checked((int)amount*size),position=bytes<=4?e+8:checked((int)U32(b,e+8));if(position<0||position>b.Length-bytes)throw new InvalidDataException("Original IFD value range.");result.Add(tag,(type,amount,position,bytes));}
 return(b,result);
}
static string[] RawChunks(string path,int page)
{
 var raw=ReadDirectory(path,page);uint[] Values(ushort tag){var t=raw.Tags[tag];if(t.Type is not(3 or 4)||t.Count>1000000)throw new InvalidDataException("Bounded declared chunk array.");return Enumerable.Range(0,(int)t.Count).Select(i=>t.Type==3?(uint)U16(raw.Bytes,t.Position+2*i):U32(raw.Bytes,t.Position+4*i)).ToArray();}
 var offsets=Values(273);var counts=Values(279);if(offsets.Length!=counts.Length)throw new InvalidDataException("Chunk array mismatch.");return offsets.Select((offset,i)=>{if(offset<8||counts[i]==0||(ulong)offset+counts[i]>(ulong)raw.Bytes.Length)throw new InvalidDataException("Declared chunk range.");return Convert.ToHexString(SHA256.HashData(raw.Bytes.AsSpan((int)offset,(int)counts[i])));}).ToArray();
}
static string[] ColorTags(string path,int page)
{var raw=ReadDirectory(path,page);return new ushort[]{347,529,530,531,532}.Select(tag=>raw.Tags.TryGetValue(tag,out var t)?tag+":"+t.Type+":"+t.Count+":"+Convert.ToHexString(SHA256.HashData(raw.Bytes.AsSpan(t.Position,t.Bytes))):tag+":Absent").ToArray();}
static ushort U16(byte[] b,int p)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p));static uint U32(byte[] b,int p)=>BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p));
