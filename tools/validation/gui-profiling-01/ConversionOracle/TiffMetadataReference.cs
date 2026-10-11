using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Tokens;

// Read raw classic TIFF IFD bytes independently of WIC and the product TIFF parser.
internal sealed class TiffMetadataReference:IDisposable
{
    static readonly HashSet<int> descriptive=[269,270,271,272,285,305,306,315,316];
    readonly FileStream file;readonly bool little;uint next;readonly HashSet<uint> seen=[];
    internal TiffMetadataReference(string path){file=File.OpenRead(path);byte[] header=Read(0,8);little=header[0]==73&&header[1]==73;if(!little&&!(header[0]==77&&header[1]==77))throw new NotSupportedException("TiffByteOrder");if(U16(header.AsSpan(2))!=42)throw new NotSupportedException("ClassicTiffMetadataOnly");next=U32(header.AsSpan(4));}
    internal object[] CompareNext(PdfDocument document,Page page){
        if(next==0||!seen.Add(next))throw new InvalidDataException("MissingOrCyclicSourceIfd");long start=next;int count=U16(Read(start,2));var tags=new List<(int Number,uint Count,byte[] Bytes)>();
        for(int i=0;i<count;i++){
            long position=start+2+i*12;byte[] entry=Read(position,12);int number=U16(entry),type=U16(entry.AsSpan(2));uint length=U32(entry.AsSpan(4));
            if(!descriptive.Contains(number))continue;if(type!=2||length>1_048_576)throw new NotSupportedException("DescriptiveTagTypeOrReferenceBudget");
            tags.Add((number,length,Read(length<=4?position+8:U32(entry.AsSpan(8)),checked((int)length))));
        }
        next=U32(Read(start+2+count*12,4));
        if(tags.Count==0&&!page.Dictionary.Data.ContainsKey("DocViewSourceTags"))return [];
        var dictionary=Resolve(Get(page.Dictionary,"DocViewSourceTags"),document) as DictionaryToken??throw new InvalidDataException("SourceTagsDictionaryMissing");
        if(dictionary.Data.Count!=tags.Count)throw new InvalidDataException("DescriptiveTagCountMismatch");
        var receipts=new List<object>();foreach(var tag in tags){
            var stream=Resolve(Get(dictionary,"T"+tag.Number),document) as StreamToken??throw new InvalidDataException("DescriptiveTagStreamMissing");
            if(Number(stream.StreamDictionary,"DocViewTiffTag")!=tag.Number||Number(stream.StreamDictionary,"DocViewTiffType")!=2||Number(stream.StreamDictionary,"DocViewTiffCount")!=tag.Count)throw new InvalidDataException("DescriptiveTagDescriptorMismatch");
            var decoded=stream.Decode(document.Structure.FilterProvider,document.Structure.TokenScanner);
            if(!decoded.Span.SequenceEqual(tag.Bytes))throw new InvalidDataException("DescriptiveTagRawBytesDiffer");
            receipts.Add(new{Tag=tag.Number,Type=2,Count=tag.Count,RawSha256=Convert.ToHexString(SHA256.HashData(tag.Bytes)),TerminatorsIncluded=true});
        }return receipts.ToArray();
    }
    static IToken Get(DictionaryToken d,string key)=>d.Data.TryGetValue(key,out var token)?token:throw new InvalidDataException("MetadataKeyMissing:"+key);
    static IToken Resolve(IToken token,PdfDocument document)=>token is IndirectReferenceToken reference?document.Structure.GetObject(reference.Data).Data:token;
    static double Number(DictionaryToken d,string key)=>Get(d,key) is NumericToken number?number.Double:throw new InvalidDataException("MetadataNumberMissing:"+key);
    byte[] Read(long position,int count){if(position<0||position>file.Length-count)throw new InvalidDataException("TiffMetadataBounds");file.Position=position;var data=new byte[count];file.ReadExactly(data);return data;}
    ushort U16(ReadOnlySpan<byte> bytes)=>little?BinaryPrimitives.ReadUInt16LittleEndian(bytes):BinaryPrimitives.ReadUInt16BigEndian(bytes);
    uint U32(ReadOnlySpan<byte> bytes)=>little?BinaryPrimitives.ReadUInt32LittleEndian(bytes):BinaryPrimitives.ReadUInt32BigEndian(bytes);
    public void Dispose()=>file.Dispose();
}
