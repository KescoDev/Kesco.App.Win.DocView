using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using PageRequest = DocView.Imaging.Contracts.PageRequest;

bool missingPaletteDiagnostic=args.Length==5&&args[4]=="--missing-palette-055";
if (args.Length != 4&&!missingPaletteDiagnostic) throw new ArgumentException("Native worker, one pinned additional file, fresh output directory, inventory required.");
string worker = Path.GetFullPath(args[0]), source = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]), inventory = Path.GetFullPath(args[3]);
const string corpusRoot = @"C:\Dev\corpus\Files";
if (!source.StartsWith(corpusRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
    output.StartsWith(@"C:\Dev\corpus\",StringComparison.OrdinalIgnoreCase) || output.StartsWith(@"C:\docView_migration\TestArchive\",StringComparison.OrdinalIgnoreCase) ||
    !worker.Contains(@"\tiff\Native\", StringComparison.OrdinalIgnoreCase) || !File.Exists(worker) || Directory.Exists(output))
    throw new InvalidDataException("Explicit additional corpus source, Native worker and fresh output required.");
using var pinned = JsonDocument.Parse(File.ReadAllText(inventory));
if (pinned.RootElement.GetProperty("Root").GetString() != corpusRoot || pinned.RootElement.GetProperty("Files").GetArrayLength() != 85)
    throw new InvalidDataException("Exact original additional85 inventory required.");
var item = pinned.RootElement.GetProperty("Files").EnumerateArray().Single(entry => entry.GetProperty("RelativePath").GetString()!.Equals(Path.GetRelativePath(corpusRoot,source),StringComparison.OrdinalIgnoreCase));
string sha = item.GetProperty("Sha256").GetString()!; long bytes = item.GetProperty("Bytes").GetInt64();
if (bytes is <= 0 or > 50L*1024*1024) throw new InvalidDataException("Additional selected-page lane allows at most50MiB source.");
if(missingPaletteDiagnostic&&(source!=@"C:\Dev\corpus\Files\tiff_problem\00006795.TIF"||sha!="7F541F5276E6543B4316325523B647479B001D1C5CBECA3E15E4C0489CF5F07E"))
    throw new InvalidDataException("Missing-palette diagnostic is bound to exact immutable source055 only.");
Directory.CreateDirectory(output); using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60)); var token = deadline.Token;
using var sampleStop = new CancellationTokenSource(); var memory = new AdditionalMemory(); bool memoryExceeded = false;
Task sampling = Task.Run(async () => { while(!sampleStop.IsCancellationRequested) { memory.Sample(); if(memory.PeakWorking > 2048L*1024*1024) {memoryExceeded=true;await deadline.CancelAsync();} try{await Task.Delay(250,sampleStop.Token);}catch(OperationCanceledException){} } });
const BindingFlags instance = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
var watch = Stopwatch.StartNew(); var checks = new List<string>(); var facts = new List<object>(); Exception? failure = null; string stage = "PinnedInput";
var nativeDiagnostics=new AdditionalDiagnostics();
string? oracleCopy = null;
bool diagnosticOutputUnreadable=false;
void Check(bool ok,string check) { if(!ok)throw new InvalidDataException(check);checks.Add(check);File.AppendAllText(Path.Combine(output,"progress.txt"),check+Environment.NewLine); }
string Hash(string path) {using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
EditingPage Page(IEditingArtifactLease lease,int page,int turns=0) => new(Guid.NewGuid(),lease.Id,page,lease.NativePages[page],new(turns),lease.NativePages[page].Bounds);
try
{
    Check(new FileInfo(source).Length==bytes && Hash(source)==sha,"PinnedInputBytesAndSha256");
    string workspace=Path.Combine(output,"work");
    await using(var provider=new ProcessEditingArtifactProvider(workspace,worker,new AdditionalNoArchive(),nativeDiagnostics,1251))
    {
        stage="ImportMetadata";using var registration=provider.RegisterImport(source);await using var input=await provider.OpenImportAsync(registration.Selection,token);
        Check(input.Sha256==sha&&input.Bytes==bytes,"ImportedImmutableSourceMatchesPinnedInventory");
        int selected=input.NativePages.Length-1;var selectedPage=Page(input,selected,1);
        facts.Add(new{Stage="Selection",SourcePages=input.NativePages.Length,SelectedOriginalPage=selected,selectedPage.Geometry,QuarterTurns=1,Format=input.PreferredOutput.ToString()});
        var graph=new DocumentEditingSnapshot(0,[selectedPage],input.PreferredOutput,true,false,false,false);
        stage="NativeOnePageRotatedPreparation";await using var prepared=await provider.PrepareNativeOutputAsync(graph,[input],token);
        Check(prepared.NativePages.Length==1&&prepared.PreferredOutput==input.PreferredOutput,"NativeOutputExactlyOneLastPageAndSameFormat");
        var descriptor=new DocumentSaveArtifact(prepared.Id,prepared.PreferredOutput,prepared.NativePages.Length,prepared.Bytes,prepared.Sha256);
        string finished=Path.Combine(output,prepared.PreferredOutput==EditingOutputFormat.Pdf?"private-oracle.pdf":"private-oracle.tif");
        {
        var borrowing=(Task)typeof(ProcessEditingArtifactProvider).GetMethod("BorrowFinishedSaveArtifactAsync",instance)!.Invoke(provider,[descriptor,token,null])!;
        await borrowing;object held=borrowing.GetType().GetProperty("Result")!.GetValue(borrowing)!;
        await using var borrowed=(IAsyncDisposable)held;
        var stream=(FileStream)held.GetType().GetField("stream",instance)!.GetValue(held)!;
        stage="SealedOutputDiagnosticCopy";
        if(stream.Length!=prepared.Bytes)throw new InvalidDataException("Finished sealed output length differs from its exact descriptor.");
        stream.Position=0;
        await using(var copy=new FileStream(finished,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous))
        {oracleCopy=finished;await stream.CopyToAsync(copy,65536,token);await copy.FlushAsync(token);}
        Check(new FileInfo(finished).Length==prepared.Bytes&&Hash(finished)==prepared.Sha256,"OwnCreateNewOutputCopyMatchesExactSealedDescriptorBeforeOracle");
        facts.Add(new{Stage="SealedOutputDiagnosticCopy",prepared.Bytes,prepared.Sha256,CopyCreatedNew=true,OriginalInnerPathDisclosed=false});
        } // The borrow's exclusive reader must drain before the provider renders the same finished lease.
        if(prepared.PreferredOutput==EditingOutputFormat.Tiff)
        {
            stage="IndependentPhysicalTiffOracle";
            if(missingPaletteDiagnostic)
            {
                facts.Add(AdditionalTiffOracle.RawMetadata(finished));
                try{facts.Add(AdditionalTiffOracle.InspectDiagnosticOutput(finished));}
                catch(InvalidDataException error){diagnosticOutputUnreadable=true;facts.Add(new{Stage="DiagnosticIndependentOutputDecoder",Readable=false,Issue=error.Message});}
                facts.Add(new{Stage="MissingPaletteSource",IndependentSourceOracle="NOT_RUN",Reason="Exact pinned single-IFD source has Photometric3 but no ColorMap320; original palette is undefined."});
                stage="DiagnosticNativeSourceAndOutputPixels";
                var expected=await AdditionalDirect.RenderAsync(worker,new(source,selected,1024,1024,1,ExpectedPages:input.NativePages.Length),token);
                var actual=await AdditionalDirect.RenderAsync(worker,new(finished,0,1024,1024,0,ExpectedPages:1),token);
                Check(expected.Width==actual.Width&&expected.Height==actual.Height&&expected.Pixels.SequenceEqual(actual.Pixels),"DiagnosticOnlyCurrentNativeSourceClockwiseAndOutputBoundedPixelsExactlyMatch");
                facts.Add(new{Stage="DiagnosticNativePixels",expected.Width,expected.Height,SourceMissingRasterBlocks=expected.HasMissingRasterBlocks,OutputMissingRasterBlocks=actual.HasMissingRasterBlocks,
                    SourcePixelSha256=Convert.ToHexString(SHA256.HashData(expected.Pixels)),OutputPixelSha256=Convert.ToHexString(SHA256.HashData(actual.Pixels)),OriginalPaletteValidity="UNDEFINED",IndependentSourceFidelity="NOT_RUN"});
            }
            else
            {
            var physical=AdditionalTiffOracle.Compare(source,selected,finished);
            facts.Add(physical);Check(physical.Compared,"IndependentFullNativeTiffPixelsExactlyMatchSourceLastPageClockwise");
            }
        }
        else
        {
            stage="IndependentPdfTextAndGeometry";
            using var originalPdf=UglyToad.PdfPig.PdfDocument.Open(source);using var resultPdf=UglyToad.PdfPig.PdfDocument.Open(finished);
            var originalPage=originalPdf.GetPage(originalPdf.NumberOfPages);var resultPage=resultPdf.GetPage(1);
            Check(resultPdf.NumberOfPages==1 && originalPage.Text==resultPage.Text,"PdfSelectedLastPageTextExactlyPreserved");
            Check(Math.Abs(resultPage.Width-originalPage.Height)<.1&&Math.Abs(resultPage.Height-originalPage.Width)<.1,"PdfOnlySelectedPageRotatedGeometry");
            facts.Add(new{Stage="PdfText",SourceTextSha256=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(originalPage.Text))),CryptographicSignatureValidity="NOT_VERIFIED"});
            stage="IndependentPdfNativePixels";
            var expected=await AdditionalDirect.RenderAsync(worker,new(source,selected,1024,1024,1,ExpectedPages:input.NativePages.Length),token);
            var actual=await provider.RenderAsync(prepared,Page(prepared,0),null,new(),1024,1024,token);
            Check(expected.Width==actual.Width&&expected.Height==actual.Height&&expected.Pixels.SequenceEqual(actual.Pixels),"PdfNativeBoundedPixelsExactlyMatchOriginalSelectedPageClockwise");
        }
        stage="CanonicalBoundedPreview";
        var direct=await AdditionalDirect.RenderAsync(worker,new(finished,0,1024,1024,0,ExpectedPages:1),token);
        var preview=await provider.RenderAsync(prepared,Page(prepared,0),null,new(),1024,1024,token);
        Check(direct.Width==preview.Width&&direct.Height==preview.Height&&direct.Pixels.SequenceEqual(preview.Pixels),"PreparedNativeDirectAndProviderBoundedPreviewExactlyMatch");
        facts.Add(new{Stage="PreparedOutput",prepared.Bytes,prepared.Sha256,PreviewWidth=preview.Width,PreviewHeight=preview.Height,
            PreviewPixelSha256=Convert.ToHexString(SHA256.HashData(preview.Pixels)),PreviewMaximumPixels=PageProtocol.MaxPixels,RawPrivatePathDisclosed=false});
    }
    stage="Release";
    var retained=Directory.Exists(workspace)?Directory.EnumerateFiles(workspace,"*",SearchOption.AllDirectories).Where(path=>!Path.GetFileName(path).StartsWith(".docview-",StringComparison.Ordinal)).ToArray():[];
    Check(retained.Length==0,"AllOwnedPrivateSourcesOutputsAndPartialsReleased");
    Check(AdditionalMemory.ChildIds().Length==0,"AllOwnedWorkersReleased");
    Check(Hash(source)==sha&&new FileInfo(source).Length==bytes,"OriginalInputUnchangedAfterPreparationAndRelease");
}
catch(Exception error){failure=error;}
finally
{
    await sampleStop.CancelAsync();await sampling;memory.Sample();
    if(oracleCopy is not null&&File.Exists(oracleCopy))
    {
        if(!Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(oracleCopy))!).Equals(Path.TrimEndingDirectorySeparator(output),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Oracle cleanup target escaped its owned output directory.");
        File.Delete(oracleCopy);
    }
    File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new{Passed=failure is null&&!memoryExceeded&&!diagnosticOutputUnreadable,FailureStage=failure is null?null:stage,
        FailureType=failure?.GetType().Name,Failure=failure?.Message,Source=source,ExpectedSha256=sha,FinalSha256=Hash(source),Bytes=bytes,
        Checks=checks,Facts=facts,ElapsedMs=watch.ElapsedMilliseconds,Memory=memory.Snapshot(),MemoryBudgetExceeded=memoryExceeded,
        DeadlineExceeded=deadline.IsCancellationRequested&&!memoryExceeded,SqlCalled=false,ArchiveWrite=false,FullExport=false,SelectedOutputPages=1,
        CryptographicPdfSignatureValidity="NOT_VERIFIED",Mode=missingPaletteDiagnostic?"MissingPalette055DiagnosticOnly":"Strict85SelectedPageFidelity",
        DiagnosticOutputIndependentlyUnreadable=diagnosticOutputUnreadable,NativeDiagnostics=nativeDiagnostics.Snapshot(),
        IndependentSourceFidelity=missingPaletteDiagnostic?"NOT_RUN_UNDEFINED_PALETTE":"See checks and failure"},new JsonSerializerOptions{WriteIndented=true}));
}
return failure is null&&!memoryExceeded&&!diagnosticOutputUnreadable?0:1;

sealed class AdditionalNoArchive:IArchiveLocationProvider
{
    public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context,int documentId,int imageId,CancellationToken token)=>throw new InvalidOperationException("Local additional corpus may never access an archive/SQL.");
}
sealed class AdditionalDiagnostics:ILogger<ProcessEditingArtifactProvider>
{
    private readonly List<object> issues=[];private readonly object gate=new();
    public IDisposable? BeginScope<TState>(TState state)where TState:notnull=>null;
    public bool IsEnabled(LogLevel level)=>true;
    public void Log<TState>(LogLevel level,EventId id,TState state,Exception? error,Func<TState,Exception?,string> formatter)
    {
        if(state is not IEnumerable<KeyValuePair<string,object?>> values)return;
        var safe=values.Where(pair=>pair.Key is "IssueCode" or "OutputRefusal").ToDictionary(pair=>pair.Key,pair=>pair.Value?.ToString());
        if(safe.Count>0)lock(gate)issues.Add(safe);
    }
    public object[] Snapshot(){lock(gate)return issues.ToArray();}
}
static class AdditionalDirect
{
    internal static async Task<PageFrame> RenderAsync(string worker,PageRequest request,CancellationToken token)
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var type=typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport",true)!;
        object transport=Activator.CreateInstance(type,flags,null,[worker,NullLogger.Instance],null)!;
        try{return await (Task<PageFrame>)type.GetMethod("RenderAsync",flags)!.Invoke(transport,[request,token])!;}
        finally{await (ValueTask)type.GetMethod("DisposeRenderSessionAsync",flags)!.Invoke(transport,null)!;}
    }
}
static class AdditionalTiffOracle
{
    internal static object RawMetadata(string path)
    {
        using var stream=File.OpenRead(path);using var reader=new BinaryReader(stream);
        bool little=reader.ReadUInt16()==0x4949;
        ushort U16(){var bytes=reader.ReadBytes(2);return little?System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes):System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(bytes);}
        uint U32(){var bytes=reader.ReadBytes(4);return little?System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes):System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes);}
        if(U16()!=42)throw new InvalidDataException("Diagnostic metadata requires classic TIFF.");
        uint offset=U32();if(offset>stream.Length-2)throw new InvalidDataException("Diagnostic first IFD outside file.");
        stream.Position=offset;int count=U16();if(count>512||offset+2L+count*12L+4>stream.Length)throw new InvalidDataException("Diagnostic IFD entry bound.");
        var scalars=new Dictionary<ushort,uint>();bool colorMap=false;
        for(int index=0;index<count;index++){ushort tag=U16(),type=U16();uint n=U32(),value=U32();if(tag==320)colorMap=true;
            if(n==1&&type is 3 or 4)scalars[tag]=type==3?(little?value&65535:value>>16):value;}
        uint next=U32();uint? Get(ushort tag)=>scalars.TryGetValue(tag,out uint value)?value:null;
        return new{Stage="DiagnosticPreparedRawIfdMetadata",Width=Get(256),Height=Get(257),BitsPerSample=Get(258),Compression=Get(259),Photometric=Get(262),
            SamplesPerPixel=Get(277),HasColorMap320=colorMap,NextIfd=next,DirectoryEntryCount=count};
    }
    internal static object InspectDiagnosticOutput(string path)
    {
        using var image=Tiff.Open(path,"r")??throw new InvalidDataException("Diagnostic prepared TIFF output is independently unreadable.");
        int width=image.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),height=image.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        if((long)width*height>32_000_000)throw new NotSupportedException("Diagnostic output exceeds32Mpixel budget.");
        var rgba=new int[checked(width*height)];
        if(!image.ReadRGBAImageOriented(width,height,rgba,Orientation.TOPLEFT))throw new InvalidDataException("Prepared diagnostic TIFF output fullpixel decode refused.");
        return new{Stage="DiagnosticPreparedOutputMetadata",Width=width,Height=height,Photometric=image.GetField(TiffTag.PHOTOMETRIC)[0].ToInt(),
            BitsPerSample=image.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt(),SamplesPerPixel=image.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt(),
            HasColorMap=image.GetField(TiffTag.COLORMAP)is not null,FullOutputDecode=true,OriginalSourcePaletteValidity="UNDEFINED_NOT_PROVEN"};
    }
    internal sealed record Result(string Stage,int SourceWidth,int SourceHeight,int OutputWidth,int OutputHeight,long Pixels,long RawBufferBytes,bool Compared);
    internal static Result Compare(string source,int page,string output)
    {
        using var original=Tiff.Open(source,"r")??throw new InvalidDataException("Independent TIFF source refused.");
        if(!original.SetDirectory(checked((short)page)))throw new InvalidDataException("Independent selected TIFF directory refused.");
        using var actual=Tiff.Open(output,"r")??throw new InvalidDataException("Independent TIFF output refused.");
        if(original.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() is < 1 or > 4 || actual.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt() is < 1 or > 4)
            throw new NotSupportedException("Independent physical oracle does not normalize axis-swapped TIFF orientation5..8; NOT_RUN.");
        int width=original.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),height=original.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        int outputWidth=actual.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),outputHeight=actual.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        long pixels=(long)width*height;
        if(pixels>32_000_000)throw new NotSupportedException("Full-native oracle exceeds explicit32Mpixel/two-buffer budget; NOT_RUN.");
        if(outputWidth!=height||outputHeight!=width)throw new InvalidDataException("Independent physical TIFF output dimensions differ from clockwise source dimensions.");
        var before=new int[checked(width*height)];var after=new int[checked(outputWidth*outputHeight)];
        if(!original.ReadRGBAImageOriented(width,height,before,Orientation.TOPLEFT)||!actual.ReadRGBAImageOriented(outputWidth,outputHeight,after,Orientation.TOPLEFT))
            throw new InvalidDataException("Independent full-native TIFF decoder refused; no pixel fidelity claim.");
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            if(before[y*width+x]!=after[x*outputWidth+(height-1-y)])throw new InvalidDataException("Full-native TIFF selected-page pixel mismatch at source("+x+","+y+").");
        return new("IndependentFullNativeTiffPixels",width,height,outputWidth,outputHeight,pixels,pixels*8,true);
    }
}
