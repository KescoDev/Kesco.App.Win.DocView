using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

public sealed class YcbcrMetadataTests:IDisposable
{
 readonly string root=Path.Combine(Path.GetTempPath(),"DocView-Ycbcr-"+Guid.NewGuid().ToString("N"));
 public YcbcrMetadataTests()=>System.IO.Directory.CreateDirectory(root);
 [Theory][InlineData(false,1,1)][InlineData(true,1,1)][InlineData(false,2,2)][InlineData(true,2,2)]
 public void AuthoredSubsetRetainsAllMetadataPayloadAndIndependentPixels(bool defaults,int horizontal,int vertical)
 {string source=Write(defaults,horizontal,vertical);if(defaults){Assert.False(Directory(source,1).ContainsKey(529));Assert.False(Directory(source,1).ContainsKey(531));}VerifySubset(source,1);}
 [Fact]
 public void ActualPinnedJpegSubsetRetainsCompressedBytesAndIndependentConsumerPixels()
 {
  const string source=@"C:\Dev\corpus\Files\00011555.TIF";
  Assert.Equal("6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA",Hash(source));
  VerifySubset(source,1);
 }
 [Theory][InlineData("missing-reference")][InlineData("subsampling-type")][InlineData("subsampling-count")]
 [InlineData("subsampling-value")][InlineData("positioning")][InlineData("reference-denominator")][InlineData("coefficients-count")]
 public void MalformedColorInterpretationCannotPublishSubset(string defect)
 {
  string source=Write(false,1,1);Mutate(source,defect);string before=Hash(source),output=Path.Combine(root,"refused.tif");
  Assert.Throws<UnsupportedDocumentFeaturesException>(()=>TiffDocumentOutputWriter.Prepare(Plan(source,1,output)));
  Assert.False(File.Exists(output));Assert.Equal(before,Hash(source));
 }
 [Theory][InlineData(1,false)][InlineData(0,true)]
 public void NewMetadataAdmissionDoesNotEnableRotationOrCrop(int turns,bool crop)
 {
  string source=Write(false,1,1),output=Path.Combine(root,"transform.tif");var plan=Plan(source,1,output);
  var page=plan.Pages[0] with{QuarterTurns=turns,Crop=crop?new(0,0,4,4):plan.Pages[0].Crop};
  Assert.Throws<UnsupportedDocumentFeaturesException>(()=>TiffDocumentOutputWriter.Prepare(plan with{Pages=[page]}));Assert.False(File.Exists(output));
 }
 [Theory][InlineData("short")][InlineData("missing")]
 public void UncompressedGroupsRequireExactDeclaredPayload(string defect)
 {
  string source=Write(false,2,2),output=Path.Combine(root,"incomplete.tif");byte[] b=File.ReadAllBytes(source);int ifd=Ifd(b,1),n=U16(b,ifd);
  int entry=Enumerable.Range(0,n).Select(i=>ifd+2+12*i).Single(e=>U16(b,e)==279);
  ushort type=U16(b,entry+2);Assert.True(type is 3 or 4);uint count=type==3?U16(b,entry+8):U32(b,entry+8);uint modified=defect=="missing"?0:count-1;
  if(type==3)BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(entry+8),(ushort)modified);else BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(entry+8),modified);File.WriteAllBytes(source,b);string before=Hash(source);
  Assert.Throws<InvalidDataException>(()=>TiffDocumentOutputWriter.Prepare(Plan(source,1,output)));Assert.False(File.Exists(output));Assert.Equal(before,Hash(source));
 }
 [Fact]
 public void WholeOriginalRemainsByteExact()
 {
  string source=Write(false,1,1),output=Path.Combine(root,"whole.tif");var plan=Plan(source,1,output);var page=plan.Pages[0];
  var result=TiffDocumentOutputWriter.Prepare(plan with{Pages=[page with{Page=page.Page with{SourcePageIndex=0}},page]});
  Assert.True(result.OriginalPassthrough);Assert.Equal(Hash(source),Hash(output));
 }
 [Fact]
 public void MissingExplicitSubsamplingIsACompatibilityGateWithoutInventedMetadata()
 {
  string source=Write(false,2,2),output=Path.Combine(root,"no-default-insertion.tif");RemoveTag(source,1,530);string before=Hash(source);Assert.False(Directory(source,1).ContainsKey(530));
  var error=Assert.Throws<UnsupportedDocumentFeaturesException>(()=>TiffDocumentOutputWriter.Prepare(Plan(source,1,output)));
  Assert.Equal(NativeOutputRefusal.TiffSamples,error.Reason);Assert.False(File.Exists(output));Assert.Equal(before,Hash(source));
 }
 [Theory][InlineData("old-jpeg")][InlineData("orientation")][InlineData("extra-samples")][InlineData("non-ycbcr")]
 public void UnsupportedProfileBoundariesRemainClosed(string defect)
 {
  string source=Write(false,1,1),output=Path.Combine(root,"profile-refused.tif");byte[] b=File.ReadAllBytes(source);int ifd=Ifd(b,1),n=U16(b,ifd);
  ushort tag=defect=="old-jpeg"?(ushort)259:defect=="orientation"?(ushort)274:defect=="non-ycbcr"?(ushort)262:(ushort)529;
  int entry=Enumerable.Range(0,n).Select(i=>ifd+2+i*12).Single(e=>U16(b,e)==tag);
  if(defect=="extra-samples")BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(entry),338);
  else BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(entry+8),defect=="old-jpeg"?(ushort)6:(ushort)2);
  File.WriteAllBytes(source,b);string before=Hash(source);
  Assert.Throws<UnsupportedDocumentFeaturesException>(()=>TiffDocumentOutputWriter.Prepare(Plan(source,1,output)));Assert.False(File.Exists(output));Assert.Equal(before,Hash(source));
 }
 void VerifySubset(string source,int selected)
 {
  string before=Hash(source),output=Path.Combine(root,"subset.tif");var result=TiffDocumentOutputWriter.Prepare(Plan(source,selected,output));
  Assert.False(result.OriginalPassthrough);Assert.Equal(1,result.PageCount);Assert.Equal(Hash(output),result.Sha256);
  var rawBefore=Directory(source,selected);var rawAfter=Directory(output,0);
  foreach(ushort tag in new ushort[]{258,259,262,274,277,278,282,283,284,296,347,529,530,531,532})
  {Assert.Equal(rawBefore.ContainsKey(tag),rawAfter.ContainsKey(tag));if(rawBefore.TryGetValue(tag,out var data))Assert.Equal(data,rawAfter[tag]);}
  var sourceChunks=Chunks(source,selected);var outputChunks=Chunks(output,0);Assert.Equal(sourceChunks.Length,outputChunks.Length);
  for(int i=0;i<sourceChunks.Length;i++)Assert.Equal(sourceChunks[i],outputChunks[i]);
  var independentBefore=Decode(source,selected);var independentAfter=Decode(output,0);
  Assert.Equal(independentBefore.Width,independentAfter.Width);Assert.Equal(independentBefore.Height,independentAfter.Height);Assert.Equal(independentBefore.Pixels,independentAfter.Pixels);
  using(var decoder=new PageDecoder())
  {var frameBefore=decoder.Render(new(source,selected,2048,2048,ExpectedPages:2));var frameAfter=decoder.Render(new(output,0,2048,2048,ExpectedPages:1));
   Assert.False(frameBefore.HasMissingRasterBlocks);Assert.False(frameAfter.HasMissingRasterBlocks);Assert.Equal(frameBefore.Width,frameAfter.Width);Assert.Equal(frameBefore.Height,frameAfter.Height);Assert.Equal(frameBefore.Pixels,frameAfter.Pixels);}
  Assert.Equal(before,Hash(source));
 }
 NativeOutputPlan Plan(string source,int selected,string output)
 {
  if(Path.GetFileName(source)=="authored.tif")
  {var authored=new NativeEditingPage(selected,8,8,300,300,Tiff:new(8,8,1,300,300,2));return new([new(source,new FileInfo(source).Length,2,Hash(source))],[new(0,authored,new(0,0,8,8),0)],output,Format:"TIF");}
  var replies=new List<NativeEditingPage>();string imported=Path.Combine(root,Guid.NewGuid().ToString("N")+".tif");
  using(var decoder=new SourcePreparationDecoder())decoder.Prepare(new(source,imported,ExpectedFormat:"TIF"),r=>{if(r.Kind=="Pages")replies.AddRange(r.Pages);});
  var page=replies[selected];return new([new(imported,new FileInfo(imported).Length,replies.Count,Hash(imported))],[new(0,page,new(0,0,page.Width,page.Height),0)],output,Format:"TIF");
 }
 string Write(bool defaults,int h,int v)
 {
  string path=Path.Combine(root,"authored.tif");using var image=Tiff.Open(path,"w")!;
  for(int page=0;page<2;page++)
  {
   image.SetField(TiffTag.IMAGEWIDTH,8);image.SetField(TiffTag.IMAGELENGTH,8);image.SetField(TiffTag.BITSPERSAMPLE,8);image.SetField(TiffTag.SAMPLESPERPIXEL,3);
   image.SetField(TiffTag.PHOTOMETRIC,Photometric.YCBCR);image.SetField(TiffTag.PLANARCONFIG,PlanarConfig.CONTIG);image.SetField(TiffTag.COMPRESSION,Compression.NONE);
   image.SetField(TiffTag.ROWSPERSTRIP,8);image.SetField(TiffTag.ORIENTATION,Orientation.TOPLEFT);image.SetField(TiffTag.XRESOLUTION,300d);image.SetField(TiffTag.YRESOLUTION,300d);image.SetField(TiffTag.RESOLUTIONUNIT,ResUnit.INCH);
   image.SetField(TiffTag.YCBCRSUBSAMPLING,h,v);
   image.SetField(TiffTag.REFERENCEBLACKWHITE,new float[]{0,255,128,255,128,255});
   if(!defaults){image.SetField(TiffTag.YCBCRCOEFFICIENTS,new float[]{.299f,.587f,.114f});image.SetField(TiffTag.YCBCRPOSITIONING,1);}
   var pixels=new List<byte>();for(int by=0;by<8;by+=v)for(int bx=0;bx<8;bx+=h){for(int y=0;y<v;y++)for(int x=0;x<h;x++)pixels.Add((byte)(40+(bx+x)*9+(by+y)*7+page*11));pixels.Add((byte)(100+bx*3));pixels.Add((byte)(120+by*3));}
   Assert.Equal(pixels.Count,image.WriteEncodedStrip(0,pixels.ToArray(),pixels.Count));Assert.True(image.WriteDirectory());
  }
  return path;
 }
 static Dictionary<ushort,byte[]> Directory(string path,int page)
 {
  byte[] b=File.ReadAllBytes(path);int offset=Ifd(b,page),n=U16(b,offset);var tags=new Dictionary<ushort,byte[]>();
  for(int i=0;i<n;i++){int e=offset+2+i*12;ushort tag=U16(b,e),type=U16(b,e+2);uint count=U32(b,e+4);int size=type switch{1 or 2 or 6 or 7=>1,3 or 8=>2,4 or 9 or 11=>4,5 or 10 or 12=>8,_=>throw new InvalidDataException()};int bytes=checked((int)count*size),position=bytes<=4?e+8:checked((int)U32(b,e+8));var value=new byte[6+bytes];BinaryPrimitives.WriteUInt16LittleEndian(value,type);BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(2),count);b.AsSpan(position,bytes).CopyTo(value.AsSpan(6));tags.Add(tag,value);}
  return tags;
 }
 static byte[][] Chunks(string path,int page)
 {
  var tags=Directory(path,page);byte[] bytes=File.ReadAllBytes(path);
  uint[] Values(ushort tag){byte[] data=tags[tag];ushort type=U16(data,0);int count=checked((int)U32(data,2));Assert.True(type is 3 or 4);return Enumerable.Range(0,count).Select(i=>type==3?(uint)U16(data,6+2*i):U32(data,6+4*i)).ToArray();}
  var offsets=Values(273);var counts=Values(279);Assert.Equal(offsets.Length,counts.Length);var chunks=new byte[offsets.Length][];
  for(int i=0;i<chunks.Length;i++){Assert.InRange(offsets[i],8u,(uint)bytes.Length);Assert.InRange(counts[i],1u,(uint)bytes.Length-offsets[i]);chunks[i]=bytes.AsSpan(checked((int)offsets[i]),checked((int)counts[i])).ToArray();}
  return chunks;
 }
 static (int Width,int Height,int[] Pixels) Decode(string path,int page)
 {using var image=Tiff.Open(path,"r")!;Assert.True(image.SetDirectory((short)page));int w=image.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),h=image.GetField(TiffTag.IMAGELENGTH)[0].ToInt();Assert.InRange((long)w*h,1,4_000_000);var pixels=new int[w*h];Assert.True(image.ReadRGBAImageOriented(w,h,pixels,Orientation.TOPLEFT));return(w,h,pixels);}
 static void RemoveTag(string path,int page,ushort tag)
 {byte[] b=File.ReadAllBytes(path);int ifd=Ifd(b,page),n=U16(b,ifd);int ordinal=Enumerable.Range(0,n).Single(i=>U16(b,ifd+2+12*i)==tag),e=ifd+2+12*ordinal;uint next=U32(b,ifd+2+n*12);Buffer.BlockCopy(b,e+12,b,e,(n-ordinal-1)*12);BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(ifd),(ushort)(n-1));BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(ifd+2+(n-1)*12),next);File.WriteAllBytes(path,b);}
 static void Mutate(string path,string defect)
 {
  byte[] b=File.ReadAllBytes(path);int ifd=Ifd(b,1),n=U16(b,ifd);ushort tag=defect.StartsWith("subsampling")?(ushort)530:defect=="positioning"?(ushort)531:defect=="coefficients-count"?(ushort)529:(ushort)532;
  int e=Enumerable.Range(0,n).Select(i=>ifd+2+i*12).Single(e=>U16(b,e)==tag);
  if(defect=="missing-reference")
  {int ordinal=(e-ifd-2)/12;uint next=U32(b,ifd+2+n*12);Buffer.BlockCopy(b,e+12,b,e,(n-ordinal-1)*12);BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(ifd),(ushort)(n-1));BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(ifd+2+(n-1)*12),next);}
  else if(defect=="subsampling-type")BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(e+2),4);
  else if(defect is "subsampling-count" or "coefficients-count")BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(e+4),1);
  else if(defect is "subsampling-value" or "positioning")BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(e+8),3);
  else BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(checked((int)U32(b,e+8))+4),0);
  File.WriteAllBytes(path,b);
 }
 static int Ifd(byte[] bytes,int page){Assert.Equal((byte)73,bytes[0]);int offset=checked((int)U32(bytes,4));for(int i=0;i<page;i++)offset=checked((int)U32(bytes,offset+2+12*U16(bytes,offset)));return offset;}
 static ushort U16(byte[] b,int p)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p));static uint U32(byte[] b,int p)=>BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p));
 static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
 public void Dispose(){string target=Path.GetFullPath(root);if(!target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(target).StartsWith("DocView-Ycbcr-",StringComparison.Ordinal))throw new InvalidOperationException("Invalid owned metadata fixture cleanup target.");System.IO.Directory.Delete(target,true);}
}
