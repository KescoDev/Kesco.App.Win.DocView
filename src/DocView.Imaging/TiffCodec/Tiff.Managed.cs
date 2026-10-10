using M = BitMiracle.LibTiff.Classic;
namespace DocView.Imaging.TiffCodec;

internal sealed class Tiff : IDisposable
{
 private static readonly Lazy<DocView.Imaging.Contracts.TiffBackendIdentity> identity=new(CreateIdentity);
 internal static DocView.Imaging.Contracts.TiffBackendIdentity Identity()=>identity.Value;
 private static DocView.Imaging.Contracts.TiffBackendIdentity CreateIdentity()
 {
  using var memory=new MemoryStream();
  using var probe=M.Tiff.ClientOpen("DocView-codec-identity","wl",memory,new M.TiffStream()) ?? throw new InvalidDataException("Managed TIFF codec identity unavailable.");
  (int Scheme,string Name)[] codecs=[(1,"None"),(3,"CCITT-G3"),(4,"CCITT-G4"),(5,"LZW"),(6,"OldJPEG"),(7,"JPEG"),(8,"Deflate"),(32773,"PackBits")];
  return new("Managed",typeof(M.Tiff).Assembly.GetName().Version!.ToString(),null,false,
   codecs.Where(codec=>probe.IsCodecConfigured((M.Compression)codec.Scheme)).Select(codec=>codec.Name).ToArray());
 }
 private readonly M.Tiff file;
 private static TResult Timed<TResult>(string stage,Func<TResult> action){using var timing=TiffDiagnostics.Measure(stage);return action();}
 private Tiff(M.Tiff file) => this.file=file;
 internal static Tiff? Open(string path,string mode) => Timed("MetadataDirectory",()=>M.Tiff.Open(path,mode) is { } file ? new Tiff(file) : null);
 internal static Tiff? ClientOpen(string name,string mode,object data,TiffStream stream) =>
  M.Tiff.ClientOpen(name,mode,data,new StreamAdapter(stream)) is { } file ? new(file) : null;
 internal int NumberOfDirectories() => Timed("MetadataDirectory",()=>file.NumberOfDirectories());
 internal bool SetDirectory(short index) => Timed("MetadataDirectory",()=>file.SetDirectory(index));
 internal bool SetSubDirectory(long offset) => Timed("MetadataDirectory",()=>file.SetSubDirectory(offset));
 internal long CurrentDirOffset() => Timed("MetadataDirectory",()=>file.CurrentDirOffset());
 internal bool ReadDirectory() => Timed("MetadataDirectory",()=>file.ReadDirectory());
 internal bool IsTiled()=>file.IsTiled();
 internal bool IsMSB2LSB()=>file.IsMSB2LSB();
 internal int ScanlineSize()=>file.ScanlineSize();
 internal int TileRowSize()=>file.TileRowSize();
 internal int NumberOfTiles()=>file.NumberOfTiles();
 internal bool ReadRGBAStrip(int row,int[] pixels) => Timed("ReadDecodeCombined",()=>file.ReadRGBAStrip(row,pixels));
 internal bool ReadRGBATile(int x,int y,int[] pixels) => Timed("ReadDecodeCombined",()=>file.ReadRGBATile(x,y,pixels));
 internal int ReadEncodedStrip(int strip,byte[] bytes,int offset,int count) => Timed("ReadDecodeCombined",()=>file.ReadEncodedStrip(strip,bytes,offset,count));
 internal int ReadEncodedTile(int tile,byte[] bytes,int offset,int count) => Timed("ReadDecodeCombined",()=>file.ReadEncodedTile(tile,bytes,offset,count));
 internal int WriteEncodedTile(int tile,byte[] bytes,int count) => Timed("Encode",()=>file.WriteEncodedTile(tile,bytes,count));
 internal bool WriteDirectory() => Timed("Encode",()=>file.WriteDirectory());
 internal FieldValue[]? GetField(TiffTag tag) => Timed("MetadataDirectory",()=>Wrap(file.GetField((M.TiffTag)tag)));
 internal FieldValue[]? GetFieldDefaulted(TiffTag tag) => Timed("MetadataDirectory",()=>Wrap(file.GetFieldDefaulted((M.TiffTag)tag)));
 private static FieldValue[]? Wrap(M.FieldValue[]? values)=>values?.Select(value=>new FieldValue(value.Value)).ToArray();
 internal bool SetField(TiffTag tag,params object[] values) => Timed("MetadataDirectory",()=>file.SetField((M.TiffTag)tag,values));
 internal void MergeFieldInfo(TiffFieldInfo[] info,int count)=>file.MergeFieldInfo(info.Select(f=>
  new M.TiffFieldInfo((M.TiffTag)f.Tag,f.ReadCount,f.WriteCount,(M.TiffType)f.Type,(short)f.Bit,f.Changeable,f.PassCount,f.Name)).ToArray(),count);
 public void Dispose()=>file.Dispose();
 internal static void EncodeDeflateTile(Stream output,byte[] pixels,int bits,int channels,int tileSize)
 {
  using var timing=TiffDiagnostics.Measure("Encode");
  using var codec=new System.IO.Compression.ZLibStream(output,System.IO.Compression.CompressionLevel.Fastest,leaveOpen:true);
  codec.Write(pixels);
 }
 private sealed class StreamAdapter(TiffStream stream):M.TiffStream
 {
  public override int Read(object d,byte[] b,int o,int c)=>stream.Read(d,b,o,c);
  public override void Write(object d,byte[] b,int o,int c)=>stream.Write(d,b,o,c);
  public override long Seek(object d,long o,SeekOrigin s)=>stream.Seek(d,o,s);
  public override long Size(object d)=>stream.Size(d);
  public override void Close(object d)=>stream.Close(d);
 }
}
