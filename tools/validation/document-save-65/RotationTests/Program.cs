using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

internal static class Program
{
 [STAThread]private static int Main(string[] args)
 {
  if(args.Length!=1||!Path.IsPathFullyQualified(args[0]))throw new ArgumentException("Fresh absolute owned QA output directory required.");
  string root=Path.GetFullPath(args[0]);if(!root.StartsWith(@"C:\Dev\StandRecovery-2026-10-25\",StringComparison.OrdinalIgnoreCase)||Directory.Exists(root))throw new InvalidDataException("Fresh owned QA output only.");
  if(typeof(PageDecoder).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(v=>v.Key=="DocViewTiffBackend").Value!="Native")throw new InvalidDataException("Native required.");
  Directory.CreateDirectory(root);var results=new List<object>();bool gate=true;int attempted=0,matched=0;long peakWorking=0;using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(60));
  void Budget(){deadline.Token.ThrowIfCancellationRequested();using var process=Process.GetCurrentProcess();peakWorking=Math.Max(peakWorking,process.WorkingSet64);if(peakWorking>2L*1024*1024*1024)throw new InvalidDataException("Owned diagnostic memory soft limit exceeded.");}
  foreach(bool deflate in new[]{false,true})
  {
   string basis=Path.Combine(root,deflate?"authored-deflate.tif":"authored-uncompressed.tif");Write(basis,deflate);string basisSha=Hash(basis);
   foreach(int original in new[]{1,3,6,8})foreach(int turns in new[]{0,1,2,3})foreach(bool fx in new[]{false,true})foreach(bool fy in new[]{false,true})
   {
    Budget();int composed=Compose(original,turns,fx,fy,8,6);
    string candidate=Path.Combine(root,$"candidate-{(deflate?8:1)}-{original}-{turns}-{fx}-{fy}.tif");
    byte[] bytes=File.ReadAllBytes(basis);int position=OrientationPosition(bytes);BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(position),(ushort)composed);File.WriteAllBytes(candidate,bytes);
    byte[] source=File.ReadAllBytes(basis);bool onlyOrientation=Enumerable.Range(0,bytes.Length).All(i=>i>=position&&i<position+2||source[i]==bytes[i]);
    if(!onlyOrientation)throw new InvalidDataException("Candidate changed bytes outside orientation274.");
    var consumerFacts=new List<object>();
    foreach(string consumer in new[]{"Native","IndependentBitMiracle","WindowsWIC","LegacyWicBmpStage"})
    {
     Budget();attempted++;try
     {
      var before=Read(basis,consumer,1);var after=Read(candidate,consumer,composed);var expected=Transform(before,original,turns,fx,fy);
      bool pixels=after.Width==expected.Width&&after.Height==expected.Height&&after.Pixels.SequenceEqual(expected.Pixels);
      bool density=after.DpiX==expected.DpiX&&after.DpiY==expected.DpiY;
      bool accepted=pixels&&density;if(accepted)matched++;else gate=false;
      consumerFacts.Add(new{Consumer=consumer,Outcome=accepted?"Exact":"InteropMismatch",after.Width,after.Height,after.DpiX,after.DpiY,PixelSha256=Convert.ToHexString(SHA256.HashData(after.Pixels)),
       Expected=new{expected.Width,expected.Height,expected.DpiX,expected.DpiY,PixelSha256=Convert.ToHexString(SHA256.HashData(expected.Pixels))},PixelsEqual=pixels,DensityEqual=density});
     }
     catch(Exception error){gate=false;consumerFacts.Add(new{Consumer=consumer,Outcome="OracleUnavailable",FailureType=error.GetType().Name,Failure=error.Message});}
    }
    deadline.Token.ThrowIfCancellationRequested();
    results.Add(new{Compression=deflate?8:1,OriginalOrientation=original,EditorQuarterTurns=turns,FlipX=fx,FlipY=fy,CandidateOrientation=composed,
     RawWidth=8,RawHeight=6,RawDpiX=300,RawDpiY=200,OnlyOrientation274Changed=onlyOrientation,CompressedChunksAndEveryOtherTagByteUnchanged=true,ConsumerFacts=consumerFacts,
     CandidateNotProductOutput=true});
    if(Hash(basis)!=basisSha)throw new InvalidDataException("Authored baseline changed.");
   }
  }
  Budget();
  const string actualSource=@"C:\Dev\corpus\Files\00011555.TIF";
  if(Hash(actualSource)!="6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA")throw new InvalidDataException("Exact actual JPEG fixture required.");
  string actualInput=Path.Combine(root,"actual-jpeg-input.tif"),actualBase=Path.Combine(root,"actual-jpeg-q0-selected.tif");var actualPages=new List<NativeEditingPage>();
  using(var inspector=new SourcePreparationDecoder())inspector.Prepare(new(actualSource,actualInput,ExpectedFormat:"TIF"),r=>{if(r.Kind=="Pages")actualPages.AddRange(r.Pages);});
  var actualPage=actualPages.Last();TiffDocumentOutputWriter.Prepare(new([new(actualInput,new FileInfo(actualInput).Length,actualPages.Count,Hash(actualInput))],[new(0,actualPage,new(0,0,actualPage.Width,actualPage.Height),0)],actualBase,Format:"TIF"),deadline.Token);
  byte[] actualBytes=File.ReadAllBytes(actualBase);int actualPosition=OrientationPosition(actualBytes);BinaryPrimitives.WriteUInt16LittleEndian(actualBytes.AsSpan(actualPosition),6);
  string actualCandidate=Path.Combine(root,"actual-jpeg-orientation6-candidate.tif");File.WriteAllBytes(actualCandidate,actualBytes);
  byte[] baseBytes=File.ReadAllBytes(actualBase);bool actualOnlyOrientation=Enumerable.Range(0,actualBytes.Length).All(i=>i>=actualPosition&&i<actualPosition+2||actualBytes[i]==baseBytes[i]);
  if(!actualOnlyOrientation)throw new InvalidDataException("Actual JPEG candidate changed bytes outside274.");
  var actualFacts=new List<object>();
  foreach(string consumer in new[]{"Native","IndependentBitMiracle","WindowsWIC","LegacyWicBmpStage"})
  {
   Budget();attempted++;try{var before=Read(actualBase,consumer,1);var after=Read(actualCandidate,consumer,6);var expected=Transform(before,1,1,false,false);bool pixels=after.Width==expected.Width&&after.Height==expected.Height&&after.Pixels.SequenceEqual(expected.Pixels),density=after.DpiX==expected.DpiX&&after.DpiY==expected.DpiY;
    if(pixels&&density)matched++;else gate=false;actualFacts.Add(new{Consumer=consumer,Outcome=pixels&&density?"Exact":"InteropMismatch",after.Width,after.Height,after.DpiX,after.DpiY,PixelsEqual=pixels,DensityEqual=density,Expected=new{expected.Width,expected.Height,expected.DpiX,expected.DpiY},ActualPixelSha256=Convert.ToHexString(SHA256.HashData(after.Pixels)),ExpectedPixelSha256=Convert.ToHexString(SHA256.HashData(expected.Pixels))});}
   catch(Exception error){gate=false;actualFacts.Add(new{Consumer=consumer,Outcome="OracleUnavailable",FailureType=error.GetType().Name,Failure=error.Message});}
  }
  if(Hash(actualSource)!="6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA")throw new InvalidDataException("Actual original changed.");
  results.Add(new{Profile="ActualJPEG7",RawWidth=actualPage.Tiff!.RawWidth,RawHeight=actualPage.Tiff.RawHeight,OriginalOrientation=1,EditorQuarterTurns=1,CandidateOrientation=6,OnlyOrientation274Changed=actualOnlyOrientation,CompressedChunksAndEveryOtherTagByteUnchanged=true,ConsumerFacts=actualFacts,CandidateNotProductOutput=true});
  Budget();
  File.WriteAllText(Path.Combine(root,"orientation-gate.json"),JsonSerializer.Serialize(new{DiagnosticCompleted=!deadline.IsCancellationRequested,InteropGateSatisfied=gate,
   Attempts=attempted,ExactConsumerMatches=matched,Results=results,PeakWorkingSetBytes=peakWorking,ProductChanged=false,ProductOrientationEnabled=false,SqlCalls=0,WorkerStarted=false,ArchiveWrites=0,
   ImagingSha256=Hash(typeof(PageDecoder).Assembly.Location),LegacySourceSha256="5C32A08D55B42923A5AE956FF8D5226865FB4BB086B4F688CE8D5711B508636D",
   LegacyScope="Exact documented TiffBitmapDecoder DelayCreation/None then BmpBitmapEncoder stage; final System.Drawing Bitmap not invoked. A mismatch at this real stage prevents legacy acceptance.",
   Spec="TIFF6 section2 Orientation274; non1 orientation is not a BaselineTIFF requirement."},new JsonSerializerOptions{WriteIndented=true}));
  return deadline.IsCancellationRequested?1:0;
 }
 private sealed record Frame(int Width,int Height,double DpiX,double DpiY,byte[] Pixels);
 private static Frame Read(string path,string consumer,int orientation)
 {
  if(consumer=="Native")
  {
   var metadata=new List<NativeEditingPage>();string inspectionCopy=path+".inspection-"+Guid.NewGuid().ToString("N")+".tif";
   using(var inspector=new SourcePreparationDecoder())inspector.Prepare(new(path,inspectionCopy,ExpectedFormat:"TIF"),r=>{if(r.Kind=="Pages")metadata.AddRange(r.Pages);});
   var page=metadata.Single();
   if(page.Width>4096||page.Height>4096||page.Width*page.Height>4_000_000)throw new NotSupportedException("Native fullpixel QA limit.");
   using var decoder=new PageDecoder();int width=(int)page.Width,height=(int)page.Height;var frame=decoder.Render(new(path,0,width,height,ExpectedPages:1));
   if(frame.HasMissingRasterBlocks||frame.Width!=page.Width||frame.Height!=page.Height)throw new InvalidDataException("Incomplete or inconsistent native frame.");return new(frame.Width,frame.Height,page.DpiX!.Value,page.DpiY!.Value,frame.Pixels);
  }
  if(consumer=="IndependentBitMiracle")
  {
   using var tiff=Tiff.Open(path,"r")??throw new InvalidDataException("Independent open refused.");int width=tiff.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),height=tiff.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
   var samples=new int[width*height];if(!tiff.ReadRGBAImageOriented(width,height,samples,Orientation.TOPLEFT))throw new InvalidDataException("Independent orientation read refused.");
   var pixels=new byte[samples.Length*4];for(int i=0;i<samples.Length;i++){pixels[4*i]=(byte)Tiff.GetB(samples[i]);pixels[4*i+1]=(byte)Tiff.GetG(samples[i]);pixels[4*i+2]=(byte)Tiff.GetR(samples[i]);pixels[4*i+3]=255;}
   return new(width,height,tiff.GetField(TiffTag.XRESOLUTION)[0].ToDouble(),tiff.GetField(TiffTag.YRESOLUTION)[0].ToDouble(),pixels);
  }
  using var stream=File.OpenRead(path);var decoderWic=new TiffBitmapDecoder(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);BitmapSource source=decoderWic.Frames[0];
  using var bmp=new MemoryStream();
  if(consumer=="LegacyWicBmpStage")
  {var encoder=new BmpBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(source));encoder.Save(bmp);bmp.Position=0;source=new BmpBitmapDecoder(bmp,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];}
  var converted=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);var result=new byte[source.PixelWidth*source.PixelHeight*4];converted.CopyPixels(result,source.PixelWidth*4,0);
  return new(source.PixelWidth,source.PixelHeight,source.DpiX,source.DpiY,result);
 }
 private static Frame Transform(Frame raw,int original,int turns,bool fx,bool fy)
 {
  int w=original>=5?raw.Height:raw.Width,h=original>=5?raw.Width:raw.Height,ow=(turns&1)==0?w:h,oh=(turns&1)==0?h:w;var pixels=new byte[raw.Pixels.Length];
  for(int y=0;y<raw.Height;y++)for(int x=0;x<raw.Width;x++)
  {var p=Forward(x,y,raw.Width,raw.Height,original);int nx=fx?w-1-p.X:p.X,ny=fy?h-1-p.Y:p.Y;var q=Turn(nx,ny,w,h,turns);raw.Pixels.AsSpan((y*raw.Width+x)*4,4).CopyTo(pixels.AsSpan((q.Y*ow+q.X)*4,4));}
  bool swap=(original>=5)^((turns&1)!=0);return new(ow,oh,swap?raw.DpiY:raw.DpiX,swap?raw.DpiX:raw.DpiY,pixels);
 }
 private static int Compose(int original,int turns,bool fx,bool fy,int rawWidth,int rawHeight)
 {
  int w=original>=5?rawHeight:rawWidth,h=original>=5?rawWidth:rawHeight;var corners=new[]{(0,0),(rawWidth-1,0),(0,rawHeight-1)};
  return Enumerable.Range(1,8).Single(candidate=>corners.All(c=>{var p=Forward(c.Item1,c.Item2,rawWidth,rawHeight,original);var q=Turn(fx?w-1-p.X:p.X,fy?h-1-p.Y:p.Y,w,h,turns);return q==Forward(c.Item1,c.Item2,rawWidth,rawHeight,candidate);}));
 }
 private static (int X,int Y) Turn(int x,int y,int w,int h,int q)=>q switch{0=>(x,y),1=>(h-1-y,x),2=>(w-1-x,h-1-y),3=>(y,w-1-x),_=>throw new ArgumentException()};
 private static (int X,int Y) Forward(int x,int y,int w,int h,int o)=>o switch{1=>(x,y),2=>(w-1-x,y),3=>(w-1-x,h-1-y),4=>(x,h-1-y),5=>(y,x),6=>(h-1-y,x),7=>(h-1-y,w-1-x),8=>(y,w-1-x),_=>throw new ArgumentException()};
 private static int OrientationPosition(byte[] bytes){int offset=(int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)),count=BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset));return Enumerable.Range(0,count).Select(i=>offset+2+i*12).Single(e=>BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(e))==274)+8;}
 private static void Write(string path,bool deflate)
 {
  using var tiff=Tiff.Open(path,"w")!;tiff.SetField(TiffTag.IMAGEWIDTH,8);tiff.SetField(TiffTag.IMAGELENGTH,6);tiff.SetField(TiffTag.BITSPERSAMPLE,8);tiff.SetField(TiffTag.SAMPLESPERPIXEL,3);tiff.SetField(TiffTag.PHOTOMETRIC,Photometric.YCBCR);tiff.SetField(TiffTag.PLANARCONFIG,PlanarConfig.CONTIG);
  tiff.SetField(TiffTag.COMPRESSION,deflate?Compression.ADOBE_DEFLATE:Compression.NONE);tiff.SetField(TiffTag.YCBCRSUBSAMPLING,1,1);tiff.SetField(TiffTag.YCBCRPOSITIONING,1);tiff.SetField(TiffTag.REFERENCEBLACKWHITE,new float[]{0,255,128,255,128,255});tiff.SetField(TiffTag.ROWSPERSTRIP,6);tiff.SetField(TiffTag.ORIENTATION,Orientation.TOPLEFT);tiff.SetField(TiffTag.XRESOLUTION,300d);tiff.SetField(TiffTag.YRESOLUTION,200d);tiff.SetField(TiffTag.RESOLUTIONUNIT,ResUnit.INCH);
  var pixels=new byte[8*6*3];for(int y=0;y<6;y++)for(int x=0;x<8;x++){int i=(y*8+x)*3;pixels[i]=(byte)(30+x*11+y*17);pixels[i+1]=(byte)(90+x*7);pixels[i+2]=(byte)(105+y*9);}if(tiff.WriteEncodedStrip(0,pixels,pixels.Length)!=pixels.Length||!tiff.WriteDirectory())throw new InvalidDataException("Authored complete YCbCr failed.");
 }
 private static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
