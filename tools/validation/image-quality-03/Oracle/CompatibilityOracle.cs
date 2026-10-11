using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class CompatibilityOracle
{
    internal static int Generate(string directory)
    {
        Directory.CreateDirectory(directory);var cases=new List<object>();
        foreach(string kind in new[]{"rgb-contiguous","rgb-planar","palette","gray-packbits-black","gray-packbits-white"}){
            int w=18,h=12;bool gray=kind.StartsWith("gray");bool planar=kind=="rgb-planar",palette=kind=="palette",white=kind.EndsWith("white");
            int[] rgb=new int[w*h*3];for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int stripe=x/6,offset=(y*w+x)*3;for(int c=0;c<3;c++)rgb[offset+c]=gray?((x/3+y/3)%2==0?0:255):((c==stripe)^(y>=6)?255:0);
            }
            string path=Path.Combine(directory,kind+".tif");WriteTiff(path,w,h,rgb,planar,palette,gray,white);
            var fixture=new{Schema="DOCVIEW-SMALL-COMPATIBILITY-ORACLE-v1",Name=kind,Format="TIF",Width=w,Height=h,Rgb=rgb,SourceSha256=Hash(path),Compression=gray?"PackBits":"None",Photometric=palette?"Palette":gray?(white?"MINISWHITE":"MINISBLACK"):"RGB",Planar=planar?2:1,Applicability="Small correctness fixture only; colour cases must retain colour; not archive/performance corpus",Tolerance=0};
            File.WriteAllText(path+".json",JsonSerializer.Serialize(fixture));cases.Add(new{Path=path,Fixture=path+".json",Width=w,Height=h,Format="TIF"});
        }
        string pdf=Path.Combine(directory,"analytic-vector.pdf");WritePdf(pdf);
        File.WriteAllText(pdf+".json",JsonSerializer.Serialize(new{Schema="DOCVIEW-ANALYTIC-PDF-v1",Name="analytic-vector",Format="PDF",Width=64,Height=48,SourceSha256=Hash(pdf),MediaBox=new[]{0,0,64,48},Text="DocView Oracle",BlackRectangle=new[]{8,12,24,20},Tolerance=1,Mask="Ignore a predeclared one-pixel band around rectangle edges and bottom text region; compare opaque interior white/black",Reference="PDF vector geometry and known text operators; no reference PDFium render; does not establish arbitrary PDF compatibility"}));
        cases.Add(new{Path=pdf,Fixture=pdf+".json",Width=64,Height=48,Format="PDF"});
        File.WriteAllText(Path.Combine(directory,"compatibility-fixtures.json"),JsonSerializer.Serialize(cases));Console.WriteLine("Generated five tiny TIFF structures and one analytical vector PDF; no registration");return 0;
    }
    internal static int Compare(string fixturePath,string actualPath,string output)
    {
        using var fixture=JsonDocument.Parse(File.ReadAllText(fixturePath));using var actual=JsonDocument.Parse(File.ReadAllText(actualPath));var f=fixture.RootElement;var a=actual.RootElement;
        int w=a.GetProperty("Width").GetInt32(),h=a.GetProperty("Height").GetInt32(),sw=f.GetProperty("Width").GetInt32(),sh=f.GetProperty("Height").GetInt32();
        if(w<1||h<1||w>512||h>512)throw new InvalidDataException("Actual dimensions out of oracle bounds");
        var bytes=a.GetProperty("Pixels").GetBytesFromBase64();if(bytes.Length!=checked(w*h*4))throw new InvalidDataException("Actual pixel payload incomplete");
        bool pdf=f.GetProperty("Format").GetString()=="PDF";int[]? rgb=pdf?null:f.GetProperty("Rgb").EnumerateArray().Select(x=>x.GetInt32()).ToArray();
        int checkedPixels=0,failedChannels=0,alphaErrors=0;double max=0,tolerance=f.GetProperty("Tolerance").GetDouble();
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            double sx=(x+.5)*sw/w,sy=(y+.5)*sh/h;
            if(pdf&&(sx<4||sx>60||sy<4||sy>40||Math.Abs(sx-8)<=1||Math.Abs(sx-32)<=1||Math.Abs(sy-16)<=1||Math.Abs(sy-36)<=1))continue;
            checkedPixels++;int p=(y*w+x)*4;if(bytes[p+3]!=255)alphaErrors++;
            for(int c=0;c<3;c++){
                double expected;
                if(pdf)expected=sx>8&&sx<32&&sy>16&&sy<36?0:255;
                else{
                    // All declared test ratios align with three-pixel colour/checker blocks. No interpolation threshold tuning.
                    if(sw%w!=0||sh%h!=0||sw/w>3||sh/h>3)throw new InvalidDataException("Unsupported oracle ratio, not UNKNOWN success");
                    expected=rgb![((Math.Min(sh-1,(int)sy)*sw)+Math.Min(sw-1,(int)sx))*3+(2-c)];
                }
                double error=Math.Abs(bytes[p+c]-expected);max=Math.Max(max,error);if(error>tolerance)failedChannels++;
            }
        }
        if(checkedPixels==0)throw new InvalidDataException("Empty analytical comparison mask");
        File.WriteAllText(output,JsonSerializer.Serialize(new{Schema="DOCVIEW-COMPATIBILITY-COMPARISON-v1",Width=w,Height=h,CheckedPixels=checkedPixels,FailedChannels=failedChannels,AlphaErrors=alphaErrors,MaximumError=max,Tolerance=tolerance,Matches=failedChannels==0&&alphaErrors==0,Reference=pdf?"Analytic PDF rectangle, preset interior mask":"Known aligned colour/checker blocks; independent of renderer",ActualSha256=Hash(actualPath),FixtureSha256=Hash(fixturePath)}));return 0;
    }
    static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    static void WriteTiff(string path,int w,int h,int[] rgb,bool planar,bool palette,bool gray,bool white)
    {
        int samples=gray||palette?1:3,strips=planar?3:1;var data=new List<byte[]>();
        for(int plane=0;plane<strips;plane++){
            using var raw=new MemoryStream();for(int y=0;y<h;y++){
                using var row=new MemoryStream();for(int x=0;x<w;x++){
                    int pixel=(y*w+x)*3;
                    if(gray)row.WriteByte((byte)(white?255-rgb[pixel]:rgb[pixel]));
                    else if(palette)row.WriteByte((byte)(x/6+(y>=6?3:0)));
                    else if(planar)row.WriteByte((byte)rgb[pixel+plane]);
                    else for(int c=0;c<3;c++)row.WriteByte((byte)rgb[pixel+c]);
                }
                byte[] bytes=row.ToArray();if(gray)raw.WriteByte((byte)(bytes.Length-1));raw.Write(bytes);
            }data.Add(raw.ToArray());
        }
        var entries=new List<(ushort Tag,ushort Type,uint Count,uint Value)>();
        int count=palette?11:10;uint extra=(uint)(8+2+count*12+4);
        uint bits=8;if(samples==3){bits=extra;extra+=6;}
        uint offsets=extra;extra+=(uint)(strips*4);uint lengths=extra;extra+=(uint)(strips*4);uint map=extra;if(palette)extra+=1536;
        uint body=extra;uint[] starts=new uint[strips];for(int i=0;i<strips;i++){starts[i]=body;body+=(uint)data[i].Length;}
        entries.AddRange(new (ushort,ushort,uint,uint)[]{(256,4,1,(uint)w),(257,4,1,(uint)h),(258,3,(uint)samples,bits),(259,3,1,gray?32773u:1u),(262,3,1,palette?3u:gray?(white?0u:1u):2u),(273,4,(uint)strips,strips==1?starts[0]:offsets),(277,3,1,(uint)samples),(278,4,1,(uint)h),(279,4,(uint)strips,strips==1?(uint)data[0].Length:lengths),(284,3,1,planar?2u:1u)});
        if(palette)entries.Add((320,3,768,map));
        using var writer=new BinaryWriter(new FileStream(path,FileMode.CreateNew));writer.Write((ushort)0x4949);writer.Write((ushort)42);writer.Write((uint)8);writer.Write((ushort)entries.Count);
        foreach(var e in entries.OrderBy(e=>e.Tag)){writer.Write(e.Tag);writer.Write(e.Type);writer.Write(e.Count);writer.Write(e.Value);}writer.Write(0u);
        if(samples==3)for(int i=0;i<3;i++)writer.Write((ushort)8);
        foreach(var offset in starts)writer.Write(offset);foreach(var bytes in data)writer.Write((uint)bytes.Length);
        if(palette)for(int channel=0;channel<3;channel++)for(int index=0;index<256;index++)writer.Write((ushort)(index<6&&((channel==index%3)^(index>=3))?65535:0));
        foreach(var bytes in data)writer.Write(bytes);
        if(writer.BaseStream.Position!=body)throw new InvalidDataException("Fixture offset accounting failed");
    }
    static void WritePdf(string path)
    {
        using var stream=new MemoryStream();void Write(string value){stream.Write(Encoding.ASCII.GetBytes(value));}
        Write("%PDF-1.4\n");var offsets=new List<long>{0};string content="0 g 8 12 24 20 re f\nBT /F1 4 Tf 2 3 Td (DocView Oracle) Tj ET\n";
        string[] objects=["<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Count 1 /Kids [3 0 R] >>","<< /Type /Page /Parent 2 0 R /MediaBox [0 0 64 48] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>","<< /Length "+Encoding.ASCII.GetByteCount(content)+" >>\nstream\n"+content+"endstream","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"];
        for(int i=0;i<objects.Length;i++){offsets.Add(stream.Position);Write((i+1)+" 0 obj\n"+objects[i]+"\nendobj\n");}
        long xref=stream.Position;Write("xref\n0 6\n0000000000 65535 f \n");foreach(long offset in offsets.Skip(1))Write(offset.ToString("D10")+" 00000 n \n");Write("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");File.WriteAllBytes(path,stream.ToArray());
    }
}
