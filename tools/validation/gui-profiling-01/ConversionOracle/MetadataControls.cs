using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using UglyToad.PdfPig;

internal static class MetadataControls
{
    internal static object[] Run(string root){
        var results=new List<object>();foreach(bool little in new[]{true,false}){
            string source=Path.Combine(root,little?"metadata-le.tif":"metadata-be.tif");byte[] data=new byte[31];data[0]=data[1]=(byte)(little?73:77);
            void U16(int offset,ushort value){if(little)BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset),value);else BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset),value);}
            void U32(int offset,uint value){if(little)BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset),value);else BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset),value);}
            U16(2,42);U32(4,8);U16(8,1);U16(10,270);U16(12,2);U32(14,5);U32(18,26);byte[] raw=[65,66,67,0,0];raw.CopyTo(data,26);File.WriteAllBytes(source,data);
            foreach(string kind in new[]{"identity","missing","bytes","terminator","count","type","number","extra"}){
                string pdf=Path.Combine(root,"metadata-"+(little?"le-":"be-")+kind+".pdf");WritePdf(pdf,raw,kind);bool passed;
                try{using var document=PdfDocument.Open(pdf);using var reader=new TiffMetadataReference(source);reader.CompareNext(document,document.GetPage(1));passed=true;}catch(InvalidDataException){passed=false;}
                results.Add(new{Case=kind,LittleEndian=little,Passed=passed,ExpectedPass=kind=="identity"});if(passed!=(kind=="identity"))throw new Exception("Raw metadata negative control:"+kind);
            }
        }return results.ToArray();
    }
    static void WritePdf(string path,byte[] source,string kind){
        byte[] raw=(byte[])source.Clone();if(kind=="bytes")raw[0]++;if(kind=="terminator")raw[^1]=1;
        using var compressed=new MemoryStream();using(var zip=new ZLibStream(compressed,CompressionLevel.Fastest,true))zip.Write(raw);
        using var file=new FileStream(path,FileMode.CreateNew);var offsets=new List<long>{0};void Text(string s)=>file.Write(Encoding.ASCII.GetBytes(s));void Obj(int id,string body){offsets.Add(file.Position);Text(id+" 0 obj\n"+body+"\nendobj\n");}
        Text("%PDF-1.4\n");Obj(1,"<< /Type /Catalog /Pages 2 0 R >>");Obj(2,"<< /Type /Pages /Count 1 /Kids [3 0 R] >>");
        Obj(3,"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 32 24] /Resources << >> /Contents 4 0 R "+(kind=="missing"?"":"/DocViewSourceTags << /T270 5 0 R "+(kind=="extra"?"/T305 5 0 R ":"")+">>")+" >>");Obj(4,"<< /Length 0 >>\nstream\nendstream");
        offsets.Add(file.Position);Text($"5 0 obj\n<< /DocViewTiffTag {(kind=="number"?269:270)} /DocViewTiffType {(kind=="type"?1:2)} /DocViewTiffCount {(kind=="count"?4:5)} /Filter /FlateDecode /Length {compressed.Length} >>\nstream\n");compressed.Position=0;compressed.CopyTo(file);Text("\nendstream\nendobj\n");long xref=file.Position;Text("xref\n0 6\n0000000000 65535 f \n");foreach(long offset in offsets.Skip(1))Text(offset.ToString("D10")+" 00000 n \n");Text("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
    }
}
