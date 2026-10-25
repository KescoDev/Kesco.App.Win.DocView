using System.Buffers.Binary;

// Bounded original metadata only; no codec, repair, strip substitution or inferred raster-completeness flag.
internal static class RawIfd
{
 internal static object Inspect(string path)
 {
  using var stream=File.OpenRead(path);using var reader=new BinaryReader(stream);
  var order=reader.ReadBytes(2);bool little=order.SequenceEqual(new byte[]{73,73});
  if(!little&&!order.SequenceEqual(new byte[]{77,77}))throw new InvalidDataException("Invalid TIFF byte order.");
  ushort U16(){var b=reader.ReadBytes(2);return little?BinaryPrimitives.ReadUInt16LittleEndian(b):BinaryPrimitives.ReadUInt16BigEndian(b);}
  uint U32(){var b=reader.ReadBytes(4);return little?BinaryPrimitives.ReadUInt32LittleEndian(b):BinaryPrimitives.ReadUInt32BigEndian(b);}
  if(U16()!=42)throw new NotSupportedException("Raw metadata supports classic TIFF only; NotExamined.");
  uint next=U32();var seen=new HashSet<uint>();var directories=new List<object>();
  while(next!=0)
  {
   if(directories.Count>=4096||!seen.Add(next)||next>stream.Length-2)throw new InvalidDataException("Bounded IFD chain invalid.");
   stream.Position=next;int count=U16();if(count>512||next+2L+12L*count+4>stream.Length)throw new InvalidDataException("IFD entry range invalid.");
   var entries=new Dictionary<ushort,(ushort Type,uint Count,uint Value,long Inline)>();
   for(int n=0;n<count;n++){ushort tag=U16(),type=U16();uint amount=U32();long inline=stream.Position;uint value=U32();if(!entries.TryAdd(tag,(type,amount,value,inline)))throw new InvalidDataException("Duplicate IFD tag.");}
   next=U32();long resume=stream.Position;
   uint[] Values(ushort tag)
   {
    if(!entries.TryGetValue(tag,out var e))return [];
    int size=e.Type switch{1=>1,3=>2,4=>4,_=>0};if(size==0||e.Count>262144)throw new NotSupportedException("Bounded raw integer tag profile unsupported.");
    long length=(long)e.Count*size,offset=length<=4?e.Inline:e.Value;if(offset<0||offset+length>stream.Length)throw new InvalidDataException("IFD value range invalid.");
    stream.Position=offset;var result=new uint[e.Count];for(int n=0;n<result.Length;n++)result[n]=size==1?reader.ReadByte():size==2?U16():U32();return result;
   }
   uint? Scalar(ushort tag)=>Values(tag) is {Length:>0} v?v[0]:null;
   object? Rational(ushort tag)
   {
    if(!entries.TryGetValue(tag,out var e))return null;
    if(e.Type!=5||e.Count!=1||e.Value>stream.Length-8)return new{Valid=false,Type=e.Type,e.Count};
    stream.Position=e.Value;uint numerator=U32(),denominator=U32();return new{Valid=true,Numerator=numerator,Denominator=denominator,Value=denominator==0?(double?)null:(double)numerator/denominator};
   }
   bool tiled=entries.ContainsKey(324)||entries.ContainsKey(325);var offsets=Values(tiled?(ushort)324:(ushort)273);var lengths=Values(tiled?(ushort)325:(ushort)279);
   var invalid=new List<object>();int invalidCount=0;
   for(int n=0;n<Math.Max(offsets.Length,lengths.Length);n++)if(n>=offsets.Length||n>=lengths.Length||offsets[n]==0||lengths[n]==0||(ulong)offsets[n]+lengths[n]>(ulong)stream.Length)
   {invalidCount++;if(invalid.Count<8)invalid.Add(new{Index=n,Offset=n<offsets.Length?(uint?)offsets[n]:null,Bytes=n<lengths.Length?(uint?)lengths[n]:null});}
   bool colorMap=entries.TryGetValue(320,out var map);
   directories.Add(new{Index=directories.Count,Width=Scalar(256),Height=Scalar(257),Orientation=Scalar(274),BitsPerSample=Values(258),Compression=Scalar(259),Photometric=Scalar(262),
    SamplesPerPixel=Scalar(277),PlanarConfiguration=Scalar(284),ResolutionUnit=Scalar(296),DpiX=Rational(282),DpiY=Rational(283),
    HasColorMap320=colorMap,ColorMapType=colorMap?(ushort?)map.Type:null,ColorMapCount=colorMap?(uint?)map.Count:null,
    Tiled=tiled,DeclaredOffsetCount=offsets.Length,DeclaredByteCountCount=lengths.Length,InvalidDeclaredChunkCount=invalidCount,FirstInvalidChunks=invalid,
    TagIds=entries.Keys.Order().ToArray()});
   stream.Position=resume;
  }
  return new{Stage="OriginalRawIfdMetadata",DirectoryCount=directories.Count,SelectedLastDirectory=directories.Count-1,Directories=directories,Repaired=false};
 }
}
