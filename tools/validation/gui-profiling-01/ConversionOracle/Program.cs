using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;

if(args.Length==2&&args[0]=="--self-test")return ReferenceControls.Run(Path.GetFullPath(args[1]));
if(args.Length==5&&args[0]=="--source-render-reference"&&args[3] is "selected" or "all"&&args[4] is "single" or "bands"){ReferencePdfWriter.Write(args[1],args[2],args[3]=="all",args[4]=="bands");return 0;}
if(args.Length is <4 or >5 || args[2] is not ("all" or "selected"))return 2;
var receipt=ConversionReference.Compare(args[0],args[1],args[2]=="all");
if(receipt.Status=="PASS"&&args.Length==5){bool banded=JsonSerializer.SerializeToElement(receipt.Pages).EnumerateArray().Any(page=>page.GetProperty("ImageCount").GetInt32()>1);ReferencePdfWriter.Write(args[0],args[4],args[2]=="all",banded);}
File.WriteAllText(args[3],JsonSerializer.Serialize(receipt,new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine(receipt.Status+": "+receipt.Reason);return receipt.Status=="PASS"?0:1;

internal sealed record ConversionReceipt(string Schema,string Status,string Reason,string SourceSha256,string PdfSha256,object[] Pages,string Scope);
internal static class ConversionReference
{
    internal const double PhysicalTolerancePoints=.0001;
    const string Scope="Independent PdfPig PDF object decoding + Windows WIC TIFF/PNG pixels. Exact embedded RGB samples and physical placement for unedited orientation1/profile-free/layer-free TIFF; not displayed-WPF/render fidelity, annotations, arbitrary PDF or codec speed.";
    internal static ConversionReceipt Compare(string source,string pdf,bool all)
    {
        var pages=new List<object>();string sourceHash=Hash(source),pdfHash=Hash(pdf);
        try{
            using var stream=File.OpenRead(source);var decoder=new TiffBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);
            using var document=PdfDocument.Open(pdf);using var sourceMetadata=new TiffMetadataReference(source);int expected=all?decoder.Frames.Count:1;
            Require(document.NumberOfPages==expected,"PageCountMismatch");
            for(int index=0;index<expected;index++){
                var frame=decoder.Frames[index];var metadata=frame.Metadata as BitmapMetadata;
                if(metadata is null||!metadata.ContainsQuery("/ifd/{ushort=282}")||!metadata.ContainsQuery("/ifd/{ushort=283}"))throw new NotSupportedException("ExplicitSourceDensityRequired");
                if(metadata.ContainsQuery("/ifd/{ushort=274}")&&Convert.ToInt32(metadata.GetQuery("/ifd/{ushort=274}"))!=1)throw new NotSupportedException("NonIdentityOrientationReferenceNotDeclared");
                if(metadata.ContainsQuery("/ifd/{ushort=32932}")||metadata.ContainsQuery("/ifd/{ushort=34675}"))throw new NotSupportedException("WangOrIccRequiresSeparateLayerColorReference");
                if(frame.ColorContexts is {Count:>0})throw new NotSupportedException("ColorProfileReferenceNotDeclared");
                int width=frame.PixelWidth,height=frame.PixelHeight;
                // Existing mega corpus is 12000x16000. Keep row-sized managed buffers and bounded image bands;
                // the external owned worker deadline/resource observer also covers WIC's internal decoder allocation.
                if((long)width*height>256_000_000||width<=0||height<=0||width>32768||height>32768)throw new NotSupportedException("IndependentReferencePageBudget");
                Require(double.IsFinite(frame.DpiX)&&double.IsFinite(frame.DpiY)&&frame.DpiX>0&&frame.DpiY>0,"InvalidSourceDensity");
                var page=document.GetPage(index+1);double pointWidth=width*72d/frame.DpiX,pointHeight=height*72d/frame.DpiY;
                Require(page.Rotation.Value==0,"UnexpectedPdfRotation");Box(page.MediaBox.Bounds,pointWidth,pointHeight,"MediaBox");Box(page.CropBox.Bounds,pointWidth,pointHeight,"CropBox");
                var images=page.GetImages().ToArray();Require(images.Length>0&&images.Length<=height,"ImageBandCountInvalid");
                Require(page.Letters.Count==0&&page.Paths.Count==0&&!page.GetAnnotations().Any(),"UnexpectedLayersInLayerFreeReference");
                var original=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
                byte[] a=new byte[checked(width*4)],b=new byte[a.Length];long differentPixels=0;int maxDelta=0;
                using var originalDigest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);using var embeddedDigest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                int sourceRow=0;var bands=new List<object>();
                foreach(var image in images){
                    int bandHeight=image.HeightInSamples;Require(image.WidthInSamples==width&&bandHeight>0&&sourceRow+bandHeight<=height,"EmbeddedBandDimensionsMismatch");
                    if(images.Length>1)Require((long)width*bandHeight<=1_048_576&&!image.Interpolate,"BandedContractBudgetOrInterpolationMismatch");
                    double bandPoints=bandHeight*72d/frame.DpiY,bottom=(height-sourceRow-bandHeight)*72d/frame.DpiY;
                    Box(image.BoundingBox,pointWidth,bandPoints,"BandPlacement",bottom);
                    if(image.MaskImage is not null||image.IsImageMask)throw new NotSupportedException("MaskedImageReferenceNotDeclared");
                    if(!image.TryGetPng(out var png))throw new NotSupportedException("IndependentImageDecoderUnsupported");
                    using var pngStream=new MemoryStream(png);var bitmap=new PngBitmapDecoder(pngStream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames.Single();
                    var embedded=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
                    for(int y=0;y<bandHeight;y++){
                        original.CopyPixels(new Int32Rect(0,sourceRow+y,width,1),a,a.Length,0);embedded.CopyPixels(new Int32Rect(0,y,width,1),b,b.Length,0);
                        originalDigest.AppendData(a);embeddedDigest.AppendData(b);
                        for(int x=0;x<width;x++){bool different=false;for(int c=0;c<4;c++){int delta=Math.Abs(a[x*4+c]-b[x*4+c]);maxDelta=Math.Max(maxDelta,delta);different|=delta!=0;}if(different)differentPixels++;}
                    }
                    bands.Add(new{FirstSourceRow=sourceRow,Width=width,Height=bandHeight,BottomPoints=bottom,HeightPoints=bandPoints,image.BitsPerComponent,image.Interpolate});sourceRow+=bandHeight;
                }
                Require(sourceRow==height,"MissingImageBandRows");
                object[] metadataReceipt=sourceMetadata.CompareNext(document,page);
                pages.Add(new{Page=index+1,Width=width,Height=height,SourceDpiX=frame.DpiX,SourceDpiY=frame.DpiY,MediaWidthPoints=page.MediaBox.Bounds.Width,MediaHeightPoints=page.MediaBox.Bounds.Height,ImageCount=images.Length,Bands=bands,DescriptiveMetadata=metadataReceipt,SourceBgraSha256=Convert.ToHexString(originalDigest.GetHashAndReset()),EmbeddedBgraSha256=Convert.ToHexString(embeddedDigest.GetHashAndReset()),DifferentPixels=differentPixels,MaxChannelDelta=maxDelta,PhysicalTolerancePoints,PixelTolerance=0,Layers="Declared absent; unexpected output layers rejected"});
                Require(differentPixels==0,"EmbeddedPixelsDiffer");
            }
            return new("DOCVIEW-INDEPENDENT-TIFF-PDF-v2","PASS","Exact embedded pixels and physical geometry preserved",sourceHash,pdfHash,pages.ToArray(),Scope);
        }catch(Exception error){return new("DOCVIEW-INDEPENDENT-TIFF-PDF-v2",error is NotSupportedException?"UNSUPPORTED_REFERENCE":"FAIL",error.GetType().Name+":"+error.Message,sourceHash,pdfHash,pages.ToArray(),Scope);}
    }
    static void Box(PdfRectangle box,double width,double height,string name,double bottom=0){Require(Math.Abs(box.BottomLeft.X)<=PhysicalTolerancePoints&&Math.Abs(box.BottomLeft.Y-bottom)<=PhysicalTolerancePoints&&Math.Abs(box.TopRight.X-width)<=PhysicalTolerancePoints&&Math.Abs(box.TopRight.Y-bottom-height)<=PhysicalTolerancePoints&&Math.Abs(box.TopLeft.X)<=PhysicalTolerancePoints&&Math.Abs(box.TopLeft.Y-bottom-height)<=PhysicalTolerancePoints&&Math.Abs(box.BottomRight.X-width)<=PhysicalTolerancePoints&&Math.Abs(box.BottomRight.Y-bottom)<=PhysicalTolerancePoints&&Math.Abs(box.Width-width)<=PhysicalTolerancePoints&&Math.Abs(box.Height-height)<=PhysicalTolerancePoints,name+"PhysicalGeometryMismatch");}
    static void Require(bool value,string reason){if(!value)throw new InvalidDataException(reason);}
    static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
}

internal static class ReferenceControls
{
    internal static int Run(string output){
        Directory.CreateDirectory(output);const int w=32,h=24;byte[] pixels=new byte[w*h*3];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)for(int c=0;c<3;c++)pixels[(y*w+x)*3+c]=(byte)(x==11?0:40+x*3+y+c*7);
        var frame=BitmapSource.Create(w,h,300,300,PixelFormats.Rgb24,null,pixels,w*3);var encoder=new TiffBitmapEncoder{Compression=TiffCompressOption.Zip};encoder.Frames.Add(BitmapFrame.Create(frame));string source=Path.Combine(output,"reference.tif");using(var file=new FileStream(source,FileMode.CreateNew))encoder.Save(file);
        var results=new List<object>();
        foreach(string kind in new[]{"identity","wrong-page","gray-bias","lost-stroke","shift","crop","unexpected-layer","flip-image","bands-identity","bands-missing","bands-duplicate","bands-reordered","bands-gap"}){
            byte[] data=(byte[])pixels.Clone();if(kind=="wrong-page")Array.Reverse(data);if(kind=="gray-bias")for(int i=0;i<data.Length;i++)data[i]++;if(kind=="lost-stroke")for(int y=0;y<h;y++)for(int c=0;c<3;c++)data[(y*w+11)*3+c]=100;
            string path=Path.Combine(output,kind+".pdf");if(kind.StartsWith("bands-"))WriteBands(path,w,h,data,kind);else WritePdf(path,w,h,data,kind);var receipt=ConversionReference.Compare(source,path,false);bool expected=kind is "identity" or "bands-identity";results.Add(new{Case=kind,ExpectedPass=expected,receipt});
            if((receipt.Status=="PASS")!=expected)throw new Exception("Negative control mismatch:"+kind+":"+receipt.Reason);
        }
        foreach(bool banded in new[]{false,true}){string reference=Path.Combine(output,banded?"render-reference-bands.pdf":"render-reference.pdf");ReferencePdfWriter.Write(source,reference,false,banded,w*h/2);var referenceReceipt=ConversionReference.Compare(source,reference,false);if(referenceReceipt.Status!="PASS")throw new Exception("IndependentReferenceWriter:"+referenceReceipt.Reason);results.Add(new{Case=banded?"reference-banded-writer-roundtrip":"reference-writer-roundtrip",ExpectedPass=true,receipt=referenceReceipt});}
        File.WriteAllText(Path.Combine(output,"metadata-controls.json"),JsonSerializer.Serialize(MetadataControls.Run(output),new JsonSerializerOptions{WriteIndented=true}));
        File.WriteAllText(Path.Combine(output,"negative-controls.json"),JsonSerializer.Serialize(results,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("PASS independent image/band controls + reference writer + 16 little/big-endian raw metadata controls");return 0;
    }
    static void WriteBands(string path,int w,int h,byte[] rgb,string kind){
        using var file=new FileStream(path,FileMode.CreateNew);var offsets=new List<long>{0};void Text(string s)=>file.Write(Encoding.ASCII.GetBytes(s));string N(double x)=>x.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);void Obj(int id,string text){offsets.Add(file.Position);Text(id+" 0 obj\n"+text+"\nendobj\n");}
        int half=h/2;double pw=w*72d/300,ph=h*72d/300,bh=half*72d/300;string Band(string name,double bottom)=>$"q {N(pw)} 0 0 {N(bh)} 0 {N(bottom)} cm /{name} Do Q\n";
        string content=kind=="bands-reordered"?Band("B",0)+Band("A",bh):Band("A",bh)+(kind=="bands-missing"?"":Band(kind=="bands-duplicate"?"A":"B",kind=="bands-gap"?.5:0));
        Text("%PDF-1.4\n");Obj(1,"<< /Type /Catalog /Pages 2 0 R >>");Obj(2,"<< /Type /Pages /Count 1 /Kids [3 0 R] >>");Obj(3,$"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(pw)} {N(ph)}] /Resources << /XObject << /A 5 0 R /B 6 0 R >> >> /Contents 4 0 R >>");Obj(4,"<< /Length "+Encoding.ASCII.GetByteCount(content)+" >>\nstream\n"+content+"endstream");
        for(int i=0;i<2;i++){int bytes=w*half*3;offsets.Add(file.Position);Text($"{5+i} 0 obj\n<< /Type /XObject /Subtype /Image /Width {w} /Height {half} /BitsPerComponent 8 /ColorSpace /DeviceRGB /Interpolate false /Length {bytes} >>\nstream\n");file.Write(rgb,i*bytes,bytes);Text("\nendstream\nendobj\n");}
        long xref=file.Position;Text("xref\n0 7\n0000000000 65535 f \n");foreach(long offset in offsets.Skip(1))Text(offset.ToString("D10")+" 00000 n \n");Text("trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
    }
    static void WritePdf(string path,int w,int h,byte[] rgb,string kind){
        using var file=new FileStream(path,FileMode.CreateNew);var offsets=new List<long>{0};void Text(string s)=>file.Write(Encoding.ASCII.GetBytes(s));string Number(double n)=>n.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
        double pw=w*72d/300,ph=h*72d/300;string content=$"q {Number(kind=="flip-image"?-pw:pw)} 0 0 {Number(ph)} {(kind=="shift"?"0.5":kind=="flip-image"?Number(pw):"0")} 0 cm /Im1 Do Q\n"+(kind=="unexpected-layer"?"0 0 1 rg 0 0 1 1 re f\n":"");
        Text("%PDF-1.4\n");void Obj(int id,string text){offsets.Add(file.Position);Text(id+" 0 obj\n"+text+"\nendobj\n");}
        Obj(1,"<< /Type /Catalog /Pages 2 0 R >>");Obj(2,"<< /Type /Pages /Count 1 /Kids [3 0 R] >>");Obj(3,$"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Number(pw)} {Number(ph)}] /CropBox [0 0 {Number(pw-(kind=="crop"?.5:0))} {Number(ph)}] /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>");Obj(4,"<< /Length "+Encoding.ASCII.GetByteCount(content)+" >>\nstream\n"+content+"endstream");offsets.Add(file.Position);Text($"5 0 obj\n<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /BitsPerComponent 8 /ColorSpace /DeviceRGB /Length {rgb.Length} >>\nstream\n");file.Write(rgb);Text("\nendstream\nendobj\n");long xref=file.Position;Text("xref\n0 6\n0000000000 65535 f \n");foreach(long value in offsets.Skip(1))Text(value.ToString("D10")+" 00000 n \n");Text("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
    }
}
