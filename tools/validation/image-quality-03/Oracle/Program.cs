using System.Security.Cryptography;
using System.Text.Json;

if(args is ["--generate-compatibility",var compatibilityDirectory])return CompatibilityOracle.Generate(compatibilityDirectory);
if(args is ["--compare-compatibility",var compatibilityFixture,var compatibilityActual,var compatibilityReceipt])return CompatibilityOracle.Compare(compatibilityFixture,compatibilityActual,compatibilityReceipt);

if(args is ["--self-test"]){Reference.SelfTest();GeometryReference.SelfTest();Console.WriteLine("PASS exact area, noninteger anisotropic footprints, edges, polarity and independent geometry coordinates/inverse");return 0;}
if(args is ["--generate",var directory]){
    Directory.CreateDirectory(directory);var cases=new List<object>();
    foreach(string pattern in new[]{"vertical-0","vertical-1","vertical-16","vertical-32","horizontal-0","horizontal-9","horizontal-18","checker","gray-ramp"})
    foreach(bool white in new[]{false,true}){
        bool binary=pattern!="gray-ramp";int w=33,h=19;var pixels=Reference.Pattern(pattern,w,h);string name=pattern+(white?"-miniswhite":"-minisblack");
        string path=Path.Combine(directory,name+".tif");TiffFixture.Write(path,w,h,pixels,binary,white);
        var expected=new[]{(11,7),(10,6),(17,5),(33,19)}.Select(size=>new{Width=size.Item1,Height=size.Item2,Values=Reference.Area(pixels,w,h,size.Item1,size.Item2)}).ToArray();
        var fixture=new{Schema="DOCVIEW-INDEPENDENT-AREA-REFERENCE-v1",Generator="owned mathematical fixture; not GUI performance corpus or archive acceptance",Seed=37019,Pattern=pattern,Width=w,Height=h,Bits=binary?1:8,Photometric=white?"MINISWHITE":"MINISBLACK",DpiX=300,DpiY=600,Compression="None",PlanarConfiguration=1,SourceIntensity=pixels,Expected=expected,TiffSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),Tolerance="Nearest byte rounding absolute intensity error <=0.500001; no threshold tuning after observations"};
        using(var file=new FileStream(Path.Combine(directory,name+".json"),FileMode.CreateNew)){JsonSerializer.Serialize(file,fixture);}
        cases.Add(new{Name=name,TiffSha256=fixture.TiffSha256,Bits=fixture.Bits,fixture.Photometric});
    }
    using(var manifest=new FileStream(Path.Combine(directory,"fixtures.json"),FileMode.CreateNew))JsonSerializer.Serialize(manifest,cases);
    Console.WriteLine("Generated 18 tiny deterministic correctness fixtures; no database registration");return 0;
}
if(args is ["--compare",var fixtureFile,var actualFile,var receiptFile]){
    using var fixture=JsonDocument.Parse(File.ReadAllText(fixtureFile));using var actual=JsonDocument.Parse(File.ReadAllText(actualFile));
    int width=actual.RootElement.GetProperty("Width").GetInt32(),height=actual.RootElement.GetProperty("Height").GetInt32();
    int[] source=fixture.RootElement.GetProperty("SourceIntensity").EnumerateArray().Select(x=>x.GetInt32()).ToArray();
    int sw=fixture.RootElement.GetProperty("Width").GetInt32(),sh=fixture.RootElement.GetProperty("Height").GetInt32();
    var reference=Reference.Area(source,sw,sh,width,height);byte[] bgra=actual.RootElement.GetProperty("Pixels").GetBytesFromBase64();
    if(bgra.Length!=checked(width*height*4))throw new InvalidDataException("Pixel payload geometry mismatch");
    double sum=0,max=0;int above=0,nonopaque=0;var actualIntensity=new double[reference.Length];for(int i=0;i<reference.Length;i++){if(bgra[4*i+3]!=255)nonopaque++;actualIntensity[i]=(bgra[4*i]+bgra[4*i+1]+bgra[4*i+2])/3d;for(int channel=0;channel<3;channel++){double error=Math.Abs(bgra[4*i+channel]-reference[i]);sum+=error;max=Math.Max(max,error);if(error>.500001)above++;}}
    string pattern=fixture.RootElement.GetProperty("Pattern").GetString()!;bool line=pattern.StartsWith("vertical-")||pattern.StartsWith("horizontal-");
    var result=new{Schema="DOCVIEW-INDEPENDENT-AREA-COMPARISON-v1",Width=width,Height=height,MeanAbsoluteIntensityError=sum/(reference.Length*3),MaximumIntensityError=max,ChannelsOutsideRoundingTolerance=above,NonopaquePixels=nonopaque,MatchesAreaOracle=above==0&&nonopaque==0,ReferenceContrast=reference.Max()-reference.Min(),ActualContrast=actualIntensity.Max()-actualIntensity.Min(),ReferenceDarkFootprints=reference.Count(x=>x<254.5),ActualDarkPixels=actualIntensity.Count(x=>x<254.5),KnownThinLineRetained=line?(bool?)(actualIntensity.Any(x=>x<254.5)):null,Oracle="Exact integer overlap weights independent of production renderer; bilinear baseline is expected to differ",FixtureSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixtureFile))),ActualReceiptSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(actualFile)))};
    File.WriteAllText(receiptFile,JsonSerializer.Serialize(result));Console.WriteLine(JsonSerializer.Serialize(result));return 0;
}
return 2;

static class Reference
{
    internal static int[] Pattern(string pattern,int w,int h){var result=new int[w*h];for(int y=0;y<h;y++)for(int x=0;x<w;x++)result[y*w+x]=pattern switch{"checker"=>((x+y)%2==0?0:255),"gray-ramp"=>(x*37+y*19+37019)%256,_ when pattern.StartsWith("vertical-")=>x==int.Parse(pattern[9..])?0:255,_ when pattern.StartsWith("horizontal-")=>y==int.Parse(pattern[11..])?0:255,_=>throw new ArgumentException("Unknown pattern")};return result;}
    internal static double[] Area(int[] source,int w,int h,int ow,int oh)
    {
        if(w is <1 or >128||h is <1 or >128||ow is <1 or >128||oh is <1 or >128||source.Length!=w*h||source.Any(x=>x is <0 or >255))throw new ArgumentException("Small oracle bounds");
        var result=new double[ow*oh];
        for(int y=0;y<oh;y++)for(int x=0;x<ow;x++){
            long sum=0;for(int sy=0;sy<h;sy++){int dy=Math.Max(0,Math.Min((sy+1)*oh,(y+1)*h)-Math.Max(sy*oh,y*h));if(dy==0)continue;
                for(int sx=0;sx<w;sx++){int dx=Math.Max(0,Math.Min((sx+1)*ow,(x+1)*w)-Math.Max(sx*ow,x*w));sum=checked(sum+(long)source[sy*w+sx]*dx*dy);}}
            result[y*ow+x]=(double)sum/(w*h);
        }return result;
    }
    internal static void SelfTest(){
        foreach(string pattern in new[]{"vertical-0","vertical-1","vertical-16","vertical-32","horizontal-0","horizontal-9","horizontal-18","checker","gray-ramp"}){
            var source=Pattern(pattern,33,19);if(!Area(source,33,19,33,19).SequenceEqual(source.Select(x=>(double)x)))throw new Exception("Identity lost");
            foreach(var dims in new[]{(11,7),(10,6),(17,5)}){var area=Area(source,33,19,dims.Item1,dims.Item2);if(Math.Abs(area.Average()-source.Average())>1e-10)throw new Exception("Global coverage conservation lost");
                var inverse=Area(source.Select(x=>255-x).ToArray(),33,19,dims.Item1,dims.Item2);if(area.Zip(inverse).Any(pair=>Math.Abs(pair.First+pair.Second-255)>1e-10))throw new Exception("Polarity symmetry lost");}
        }
        // Closed-form two-pixel footprint: 1/3 black + 2/3 white, independent of the general nested oracle.
        var ramp=Area([0,255,255],3,1,2,1);if(Math.Abs(ramp[0]-85)>1e-10||ramp[1]!=255)throw new Exception("Noninteger analytic footprint mismatch");
        // Thin edge line occupies exactly 1/3 of the first destination column, across all rows.
        var edge=Area(Pattern("vertical-0",33,19),33,19,11,7);for(int y=0;y<7;y++)if(edge[y*11]!=170)throw new Exception("Analytic line coverage mismatch");
    }
}
static class TiffFixture
{
    internal static void Write(string path,int w,int h,int[] intensity,bool binary,bool white){
        const int count=14;int rational=8+2+count*12+4,offset=rational+16,row=binary?(w+7)/8:w;byte[] pixels=new byte[row*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){int value=white?255-intensity[y*w+x]:intensity[y*w+x];if(binary){if(value!=0)pixels[y*row+x/8]|=(byte)(1<<(7-x%8));}else pixels[y*row+x]=(byte)value;}
        using var file=new FileStream(path,FileMode.CreateNew);using var writer=new BinaryWriter(file);writer.Write((byte)'I');writer.Write((byte)'I');writer.Write((ushort)42);writer.Write(8u);writer.Write((ushort)count);
        var tags=new(uint Id,uint Type,uint Value)[]{(256,4,(uint)w),(257,4,(uint)h),(258,3,binary?1u:8u),(259,3,1),(262,3,white?0u:1u),(266,3,1),(273,4,(uint)offset),(277,3,1),(278,4,(uint)h),(279,4,(uint)pixels.Length),(282,5,(uint)rational),(283,5,(uint)(rational+8)),(284,3,1),(296,3,2)};
        foreach(var tag in tags){writer.Write((ushort)tag.Id);writer.Write((ushort)tag.Type);writer.Write(1u);writer.Write(tag.Value);}writer.Write(0u);writer.Write(300u);writer.Write(1u);writer.Write(600u);writer.Write(1u);writer.Write(pixels);
    }
}
