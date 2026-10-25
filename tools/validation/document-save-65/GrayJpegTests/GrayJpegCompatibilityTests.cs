using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

public sealed class GrayJpegCompatibilityTests:IDisposable
{
 const int Width=17,Height=19;
 readonly string root=Path.Combine(Path.GetTempPath(),"DocView-GrayJpeg-"+Guid.NewGuid().ToString("N"));
 public GrayJpegCompatibilityTests()=>Directory.CreateDirectory(root);
 static bool Native=>typeof(TiffDocumentOutputWriter).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(v=>v.Key=="DocViewTiffBackend").Value=="Native";
 [Theory][InlineData(1)][InlineData(2)][InlineData(3)]
 public void MislabeledCompleteMonoJpegHasNativeLosslessGrayOutputOrExplicitManagedRefusal(int turns)
 {
  string source=Write(true),sha=Hash(source),output=Path.Combine(root,"rotated.tif");var plan=Plan(source,output,turns);
  if(!Native){var refused=Assert.Throws<UnsupportedDocumentFeaturesException>(()=>TiffDocumentOutputWriter.Prepare(plan));Assert.Equal(NativeOutputRefusal.TiffSamples,refused.Reason);Assert.False(File.Exists(output));Assert.Equal(sha,Hash(source));return;}
  var result=TiffDocumentOutputWriter.Prepare(plan);Assert.False(result.OriginalPassthrough);Assert.Equal(1,result.PageCount);
  using var actual=Tiff.Open(output,"r")!;Assert.Equal(1,actual.GetField(TiffTag.PHOTOMETRIC)[0].ToInt());Assert.Equal(1,actual.GetField(TiffTag.SAMPLESPERPIXEL)[0].ToInt());Assert.Equal(8,actual.GetField(TiffTag.BITSPERSAMPLE)[0].ToInt());Assert.Equal(8,actual.GetField(TiffTag.COMPRESSION)[0].ToInt());
  Assert.Equal((turns&1)==0?Width:Height,actual.GetField(TiffTag.IMAGEWIDTH)[0].ToInt());Assert.Equal((turns&1)==0?Height:Width,actual.GetField(TiffTag.IMAGELENGTH)[0].ToInt());
  byte[] before=DecodeGray(source,true),after=DecodeGray(output,false);int ow=(turns&1)==0?Width:Height;
  for(int y=0;y<Height;y++)for(int x=0;x<Width;x++){var q=turns switch{1=>(X:Height-1-y,Y:x),2=>(X:Width-1-x,Y:Height-1-y),_=>(X:y,Y:Width-1-x)};Assert.Equal(before[y*Width+x],after[q.Y*ow+q.X]);}
  Assert.Equal((turns&1)==0?300d:200d,actual.GetField(TiffTag.XRESOLUTION)[0].ToDouble());Assert.Equal((turns&1)==0?200d:300d,actual.GetField(TiffTag.YRESOLUTION)[0].ToDouble());
  Assert.Equal(sha,Hash(source));Assert.Equal(result.Sha256,Hash(output));
 }
 [Fact]
 public void CorrectlyLabeledGrayJpegRemainsSupported()
 {string source=Write(false),output=Path.Combine(root,"control.tif");var result=TiffDocumentOutputWriter.Prepare(Plan(source,output,1));Assert.Equal(1,result.PageCount);Assert.Equal(Width*Height,DecodeGray(output,false).Length);}
 [Theory][InlineData("missing-eoi")][InlineData("short-last")][InlineData("entropy-last")][InlineData("components-last")][InlineData("precision-last")][InlineData("width-last")]
 public void EveryCodedStripMustBeCompleteAndUniformBeforePublishingGrayOutput(string defect)
 {
  string source=Write(true);MutateLastStrip(source,defect);string sha=Hash(source),output=Path.Combine(root,"refused.tif");
  var error=Record.Exception(()=>TiffDocumentOutputWriter.Prepare(Plan(source,output,1)));Assert.NotNull(error);Assert.True(error is UnsupportedDocumentFeaturesException or InvalidDataException,error.ToString());Assert.False(File.Exists(output));Assert.Equal(sha,Hash(source));
  if(Native&&defect=="entropy-last")Assert.Equal("Incomplete or recovered mono JPEG strip.",error.Message);
 }
 [Fact]
 public void UnchangedMislabeledWholeOriginalRemainsOpaqueAndByteExact()
 {string source=Write(true),sha=Hash(source),output=Path.Combine(root,"original.tif");var result=TiffDocumentOutputWriter.Prepare(Plan(source,output,0));Assert.True(result.OriginalPassthrough);Assert.Equal(sha,Hash(output));Assert.Equal(sha,Hash(source));using var file=Tiff.Open(output,"r")!;Assert.Equal(2,file.GetField(TiffTag.PHOTOMETRIC)[0].ToInt());}
 [Theory][InlineData("crop")][InlineData("flip")][InlineData("burn")][InlineData("modified-layers")]
 public void EditingIntentsOutsideTheVerifiedGrayProfileStayRefused(string edit)
 {
  string source=Write(true),output=Path.Combine(root,"outside-profile.tif");var plan=Plan(source,output,1);var page=plan.Pages[0];
  page=edit switch{"crop"=>page with{Crop=new(0,0,Width-1,Height)},"flip"=>page with{Crop=page.Crop with{FlipX=true}},"burn"=>page with{Annotations=NativeAnnotationOutput.Burn},_=>page with{HasModifiedLayers=true}};
  Assert.Throws<UnsupportedDocumentFeaturesException>(()=>TiffDocumentOutputWriter.Prepare(plan with{Pages=[page]}));Assert.False(File.Exists(output));
 }
 private NativeOutputPlan Plan(string source,string output,int turns)
 {var page=new NativeEditingPage(0,Width,Height,300,200,Tiff:new(Width,Height,1,300,200,2));return new([new(source,new FileInfo(source).Length,1,Hash(source))],[new(0,page,new(0,0,Width,Height),turns)],output,Format:"TIF");}
 private string Write(bool wrongLabel)
 {
  string source=Path.Combine(root,"source.tif");
  using(var tiff=Tiff.Open(source,"w")!)
  {
   tiff.SetField(TiffTag.IMAGEWIDTH,Width);tiff.SetField(TiffTag.IMAGELENGTH,Height);tiff.SetField(TiffTag.BITSPERSAMPLE,8);tiff.SetField(TiffTag.SAMPLESPERPIXEL,1);tiff.SetField(TiffTag.PHOTOMETRIC,Photometric.MINISBLACK);tiff.SetField(TiffTag.PLANARCONFIG,PlanarConfig.CONTIG);tiff.SetField(TiffTag.COMPRESSION,Compression.JPEG);tiff.SetField(TiffTag.JPEGQUALITY,95);tiff.SetField(TiffTag.ROWSPERSTRIP,8);tiff.SetField(TiffTag.ORIENTATION,Orientation.TOPLEFT);tiff.SetField(TiffTag.XRESOLUTION,300d);tiff.SetField(TiffTag.YRESOLUTION,200d);tiff.SetField(TiffTag.RESOLUTIONUNIT,ResUnit.INCH);
   for(int strip=0;strip<3;strip++){int rows=Math.Min(8,Height-strip*8);var pixels=Enumerable.Range(0,rows*Width).Select(i=>(byte)(20+(i%Width)*7+(strip*8+i/Width)*3)).ToArray();Assert.Equal(pixels.Length,tiff.WriteEncodedStrip(strip,pixels,pixels.Length));}Assert.True(tiff.WriteDirectory());
  }
  // LibTiff.NET's JPEG encoder adds an RGB ReferenceBlackWhite field even to a mono source.
  // Author this controlled profile without that inapplicable field, matching the real corpus input.
  foreach(ushort colorTag in new ushort[]{529,530,531,532})RemoveOptionalTag(source,colorTag);
  if(wrongLabel){byte[] bytes=File.ReadAllBytes(source);int e=Entry(bytes,262);BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(e+8),2);File.WriteAllBytes(source,bytes);}return source;
 }
 private static void MutateLastStrip(string path,string defect)
 {
  byte[] b=File.ReadAllBytes(path);uint[] offsets=Values(b,273),counts=Values(b,279);Assert.Equal(3,offsets.Length);int start=(int)offsets[^1],length=(int)counts[^1],end=start+length,p=start+2,sof=-1,sos=-1;
  while(p<end-4){Assert.Equal(255,b[p]);while(b[p]==255)p++;byte marker=b[p++];int size=(b[p]<<8)|b[p+1];if(marker==192)sof=p;if(marker==218){sos=p+size;break;}p+=size;}
  Assert.True(sof>0&&sos>0);int countEntry=Entry(b,279),countSize=U16(b,countEntry+2)==3?2:4,countPosition=(int)U32(b,countEntry+8)+2*countSize;
  void Count(uint value){if(countSize==2)BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(countPosition),checked((ushort)value));else BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(countPosition),value);}
  if(defect=="missing-eoi"){b[end-2]=0;b[end-1]=0;}
  else if(defect=="short-last")Count((uint)(length-2));
  else if(defect=="entropy-last"){b[sos+1]=255;b[sos+2]=217;Count((uint)(sos+3-start));}
  else if(defect=="components-last")b[sof+7]=3;
  else if(defect=="precision-last")b[sof+2]=12;
  else{b[sof+5]=0;b[sof+6]=16;}
  File.WriteAllBytes(path,b);
 }
 private static byte[] DecodeGray(string path,bool normalize)
 {
  using var file=Tiff.Open(path,"r")!;if(normalize)Assert.True(file.SetField(TiffTag.PHOTOMETRIC,Photometric.MINISBLACK));int width=file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),height=file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();var result=new byte[width*height];var rgba=new int[result.Length];
  Assert.True(file.ReadRGBAImageOriented(width,height,rgba,Orientation.TOPLEFT));for(int i=0;i<rgba.Length;i++){Assert.Equal(Tiff.GetR(rgba[i]),Tiff.GetG(rgba[i]));Assert.Equal(Tiff.GetR(rgba[i]),Tiff.GetB(rgba[i]));result[i]=(byte)Tiff.GetR(rgba[i]);}return result;
 }
 private static int Entry(byte[] b,ushort tag){int offset=(int)U32(b,4),count=U16(b,offset);return Enumerable.Range(0,count).Select(i=>offset+2+i*12).Single(e=>U16(b,e)==tag);}
 private static void RemoveOptionalTag(string path,ushort tag)
 {byte[] b=File.ReadAllBytes(path);int offset=(int)U32(b,4),count=U16(b,offset);int ordinal=Enumerable.Range(0,count).FirstOrDefault(i=>U16(b,offset+2+12*i)==tag,-1);if(ordinal<0)return;int entry=offset+2+ordinal*12;uint next=U32(b,offset+2+12*count);Buffer.BlockCopy(b,entry+12,b,entry,(count-ordinal-1)*12);BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(offset),(ushort)(count-1));BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(offset+2+12*(count-1)),next);File.WriteAllBytes(path,b);}
 private static uint[] Values(byte[] b,ushort tag){int e=Entry(b,tag),count=(int)U32(b,e+4),size=U16(b,e+2)==3?2:4;Assert.True(U16(b,e+2)is 3 or 4);int pos=count*size<=4?e+8:(int)U32(b,e+8);return Enumerable.Range(0,count).Select(i=>size==2?(uint)U16(b,pos+2*i):U32(b,pos+4*i)).ToArray();}
 private static ushort U16(byte[] b,int p)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p));private static uint U32(byte[] b,int p)=>BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p));
 private static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
 public void Dispose(){string target=Path.GetFullPath(root);if(!target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(target).StartsWith("DocView-GrayJpeg-",StringComparison.Ordinal))throw new InvalidOperationException("Invalid owned gray fixture cleanup target.");Directory.Delete(target,true);}
}
