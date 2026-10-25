using System.Collections.Immutable;
using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Imaging;
using DocView.Imaging.Contracts;

public sealed class TiffDensityTests:IDisposable
{
 const int Width=7,Height=5;
 readonly string root=Path.Combine(Path.GetTempPath(),"DocView-Density-"+Guid.NewGuid().ToString("N"));
 public TiffDensityTests()=>Directory.CreateDirectory(root);
 public static IEnumerable<object[]> Matrix()
 {
  foreach(string profile in new[]{"gray","rgb","palette"})
   foreach(string density in new[]{"zero-zero","zero-positive","positive-zero","absent","unitless-positive","unitless-zero"})
    foreach(string mode in new[]{"subset","rotate","whole"})yield return [profile,density,mode];
 }
 [Theory][MemberData(nameof(Matrix))]
 public void ImportedDensitySurvivesSubsetRotationOrByteExactOriginal(string profile,string density,string mode)
 {
  var raw=Density(density);string source=Write(profile,raw.X,raw.Y,raw.Unit);string sourceSha=Hash(source);
  string prepared=Path.Combine(root,"inspected.tif");var imported=new List<NativeEditingPage>();
  using(var decoder=new SourcePreparationDecoder())decoder.Prepare(new(source,prepared,ExpectedFormat:"TIF"),reply=>{if(reply.Kind=="Pages")imported.AddRange(reply.Pages);});
  Assert.Equal(2,imported.Count);Assert.Equal(sourceSha,Hash(prepared));
  foreach(var page in imported)
  {
   Assert.Equal(Normalize(raw.X),page.Tiff!.XResolution);Assert.Equal(Normalize(raw.Y),page.Tiff.YResolution);
   Assert.Equal(raw.Unit==1?null:Normalize(raw.X),page.DpiX);Assert.Equal(raw.Unit==1?null:Normalize(raw.Y),page.DpiY);
  }
  int q=mode=="rotate"?1:0;var selected=mode=="whole"?imported.ToArray():[imported[1]];
  var pages=selected.Select(page=>new NativeOutputPage(0,page,new(0,0,Width,Height),q)).ToImmutableArray();
  string output=Path.Combine(root,"output.tif");var plan=new NativeOutputPlan([new(prepared,new FileInfo(prepared).Length,2,Hash(prepared))],pages,output,Format:"TIF");
  var result=TiffDocumentOutputWriter.Prepare(plan);
  Assert.Equal(selected.Length,result.PageCount);Assert.Equal(mode=="whole",result.OriginalPassthrough);Assert.Equal(Hash(output),result.Sha256);
  if(mode=="whole")Assert.Equal(sourceSha,Hash(output));
  for(int i=0;i<selected.Length;i++)
  {
   var before=Decode(source,selected[i].SourcePageIndex);var after=Decode(output,i);
   Assert.Equal(q==0?Width:Height,after.Width);Assert.Equal(q==0?Height:Width,after.Height);
   for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)Assert.Equal(before.Pixels[y*Width+x],after.Pixels[q==0?y*Width+x:x*Height+Height-1-y]);
   using var stored=Tiff.Open(output,"r")!;Assert.True(stored.SetDirectory((short)i));
   double? storedX=Read(stored,TiffTag.XRESOLUTION),storedY=Read(stored,TiffTag.YRESOLUTION);
   // The writer retains original density tags, including unknown zero, and rotation swaps their axes.
   // Normalized inspection facts below still report that zero as unknown, never as invented physical DPI.
   Assert.Equal(q==0?raw.X:raw.Y,storedX);Assert.Equal(q==0?raw.Y:raw.X,storedY);
   Assert.Equal(raw.Unit,stored.GetFieldDefaulted(TiffTag.RESOLUTIONUNIT)[0].ToInt());
   Assert.Equal(q==0?Normalize(raw.X):Normalize(raw.Y),result.Pages[i].Tiff!.XResolution);
   Assert.Equal(q==0?Normalize(raw.Y):Normalize(raw.X),result.Pages[i].Tiff!.YResolution);
   Assert.Equal(raw.Unit==1?null:q==0?Normalize(raw.X):Normalize(raw.Y),result.Pages[i].DpiX);
   Assert.Equal(raw.Unit==1?null:q==0?Normalize(raw.Y):Normalize(raw.X),result.Pages[i].DpiY);
   Assert.Equal(profile=="rgb"?2:profile=="palette"?3:1,stored.GetField(TiffTag.PHOTOMETRIC)[0].ToInt());
   Assert.Equal(8,stored.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt());
   if(profile=="palette")Assert.NotNull(stored.GetField(TiffTag.COLORMAP));
  }
  Assert.Equal(sourceSha,Hash(source));Assert.Equal(sourceSha,Hash(prepared));
 }
 [Theory][InlineData(-1d)][InlineData(double.NaN)][InlineData(double.PositiveInfinity)][InlineData(double.NegativeInfinity)]
 public void InvalidDensityFactCannotAuthorizeOutput(double invalid)
 {
  string source=Write("gray",300,300,2),output=Path.Combine(root,"invalid.tif");
  var page=new NativeEditingPage(0,Width,Height,invalid,300,Tiff:new(Width,Height,1,invalid,300,2));
  var plan=new NativeOutputPlan([new(source,new FileInfo(source).Length,2,Hash(source))],[new(0,page,new(0,0,Width,Height),1)],output,Format:"TIF");
  Assert.Throws<ArgumentException>(()=>TiffDocumentOutputWriter.Prepare(plan));Assert.False(File.Exists(output));
 }
 static (double? X,double? Y,int Unit) Density(string value)=>value switch{"zero-zero"=>(0,0,2),"zero-positive"=>(0,300,2),"positive-zero"=>(300,0,2),"absent"=>(null,null,2),"unitless-positive"=>(300,200,1),"unitless-zero"=>(0,300,1),_=>throw new ArgumentException()};
 static double? Normalize(double? value)=>value==0?null:value;
 string Write(string profile,double? x,double? y,int unit)
 {
  string path=Path.Combine(root,"source.tif");using var image=Tiff.Open(path,"w")!;
  for(int page=0;page<2;page++)
  {
   int channels=profile=="rgb"?3:1;
   image.SetField(TiffTag.IMAGEWIDTH,Width);image.SetField(TiffTag.IMAGELENGTH,Height);image.SetField(TiffTag.BITSPERSAMPLE,8);image.SetField(TiffTag.SAMPLESPERPIXEL,channels);
   image.SetField(TiffTag.PHOTOMETRIC,profile=="rgb"?Photometric.RGB:profile=="palette"?Photometric.PALETTE:Photometric.MINISBLACK);
   image.SetField(TiffTag.PLANARCONFIG,PlanarConfig.CONTIG);image.SetField(TiffTag.COMPRESSION,Compression.NONE);image.SetField(TiffTag.ROWSPERSTRIP,Height);image.SetField(TiffTag.ORIENTATION,Orientation.TOPLEFT);
   if(x is {} dx)image.SetField(TiffTag.XRESOLUTION,dx);if(y is {} dy)image.SetField(TiffTag.YRESOLUTION,dy);image.SetField(TiffTag.RESOLUTIONUNIT,unit);
   if(profile=="palette")image.SetField(TiffTag.COLORMAP,Enumerable.Range(0,256).Select(n=>(short)(n*257)).ToArray(),Enumerable.Range(0,256).Select(n=>(short)((255-n)*257)).ToArray(),Enumerable.Range(0,256).Select(n=>(short)((n^0x55)*257)).ToArray());
   for(int row=0;row<Height;row++)Assert.True(image.WriteScanline(Enumerable.Range(0,Width*channels).Select(n=>(byte)(n*13+row*23+page*19)).ToArray(),row));
   Assert.True(image.WriteDirectory());
  }
  return path;
 }
 static double? Read(Tiff image,TiffTag tag)=>image.GetField(tag) is {} field?field[0].ToDouble():null;
 static (int Width,int Height,int[] Pixels) Decode(string path,int page)
 {using var image=Tiff.Open(path,"r")!;Assert.True(image.SetDirectory((short)page));int width=image.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(),height=image.GetField(TiffTag.IMAGELENGTH)[0].ToInt();var pixels=new int[width*height];Assert.True(image.ReadRGBAImageOriented(width,height,pixels,Orientation.TOPLEFT));return(width,height,pixels);}
 static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
 public void Dispose(){string target=Path.GetFullPath(root);if(!target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(target).StartsWith("DocView-Density-",StringComparison.Ordinal))throw new InvalidOperationException("Invalid owned density fixture cleanup target.");Directory.Delete(target,true);}
}
