using M = BitMiracle.LibTiff.Classic;
namespace DocView.Imaging.TiffCodec;

internal sealed class Tiff : IDisposable
{
 private static readonly Lazy<DocView.Imaging.Contracts.TiffBackendIdentity> identity=new(CreateIdentity);
 internal static DocView.Imaging.Contracts.TiffBackendIdentity Identity()=>identity.Value;
 private static DocView.Imaging.Contracts.TiffBackendIdentity CreateIdentity()
 {
  using var memory=new MemoryStream();
  var probe=Library(()=>M.Tiff.ClientOpen("DocView-codec-identity","wl",memory,new M.TiffStream())) ?? throw new InvalidDataException("Managed TIFF codec identity unavailable.");
  (int Scheme,string Name)[] codecs=[(1,"None"),(3,"CCITT-G3"),(4,"CCITT-G4"),(5,"LZW"),(6,"OldJPEG"),(7,"JPEG"),(8,"Deflate"),(32773,"PackBits")];
  try { return new("Managed",typeof(M.Tiff).Assembly.GetName().Version!.ToString(),null,false,
   codecs.Where(codec=>Library(()=>probe.IsCodecConfigured((M.Compression)codec.Scheme))).Select(codec=>codec.Name).ToArray()); }
  finally { Library(probe.Dispose); }
 }
 private readonly M.Tiff file;
 private static TResult Timed<TResult>(string stage,Func<TResult> action){using var timing=TiffDiagnostics.Measure(stage);return Library(action);}
 private static TResult Library<TResult>(Func<TResult> action, string library="LibTiffNET")
 { using var interval=TiffDiagnostics.MeasureLibrary(library); try{return action();}catch{interval?.Failed();throw;} }
 private static void Library(Action action, string library="LibTiffNET")
 { using var interval=TiffDiagnostics.MeasureLibrary(library); try{action();}catch{interval?.Failed();throw;} }
 private Tiff(M.Tiff file) => this.file=file;
 internal static Tiff? Open(string path,string mode) => Timed("MetadataDirectory",()=>M.Tiff.Open(path,mode)) is { } file ? new Tiff(file) : null;
 internal static Tiff? ClientOpen(string name,string mode,object data,TiffStream stream)
 { var adapter=new StreamAdapter(stream); return Library(()=>M.Tiff.ClientOpen(name,mode,data,adapter)) is { } file ? new(file) : null; }
 internal int NumberOfDirectories() => Timed("MetadataDirectory",()=>file.NumberOfDirectories());
 internal bool SetDirectory(short index) => Timed("MetadataDirectory",()=>file.SetDirectory(index));
 internal bool SetSubDirectory(long offset) => Timed("MetadataDirectory",()=>file.SetSubDirectory(offset));
 internal long CurrentDirOffset() => Timed("MetadataDirectory",()=>file.CurrentDirOffset());
 internal bool ReadDirectory() => Timed("MetadataDirectory",()=>file.ReadDirectory());
 internal bool IsTiled()=>Library(file.IsTiled);
 internal bool IsMSB2LSB()=>Library(file.IsMSB2LSB);
 internal int ScanlineSize()=>Library(file.ScanlineSize);
 internal int TileRowSize()=>Library(file.TileRowSize);
 internal int NumberOfTiles()=>Library(file.NumberOfTiles);
 internal bool IsMissingRasterBlock(int index) => Library(() =>
 {
  bool tiled=file.IsTiled();
  var offsets=file.GetField(tiled?M.TiffTag.TILEOFFSETS:M.TiffTag.STRIPOFFSETS)?[0].TolongArray();
  var counts=file.GetField(tiled?M.TiffTag.TILEBYTECOUNTS:M.TiffTag.STRIPBYTECOUNTS)?[0].TolongArray();
  if(offsets is null||counts is null||index<0||index>=offsets.Length||index>=counts.Length)
   throw new InvalidDataException("Invalid TIFF block table.");
  return offsets[index]==0||counts[index]==0;
 });
 internal bool ReadRGBAStrip(int row,int[] pixels) => Timed("ReadDecodeCombined",()=>file.ReadRGBAStrip(row,pixels));
 internal bool ReadRGBATile(int x,int y,int[] pixels) => Timed("ReadDecodeCombined",()=>file.ReadRGBATile(x,y,pixels));
 internal int ReadEncodedStrip(int strip,byte[] bytes,int offset,int count) => Timed("ReadDecodeCombined",()=>file.ReadEncodedStrip(strip,bytes,offset,count));
 // No per-handle warning-complete contract exists in this compatibility adapter.
 internal int ReadEncodedStripStrict(int strip,byte[] bytes,int count) => throw new DocView.Imaging.UnsupportedDocumentFeaturesException(DocView.Imaging.Contracts.NativeOutputRefusal.TiffSamples);
 internal int ReadEncodedTile(int tile,byte[] bytes,int offset,int count) => Timed("ReadDecodeCombined",()=>file.ReadEncodedTile(tile,bytes,offset,count));
 internal int WriteEncodedTile(int tile,byte[] bytes,int count) => Timed("Encode",()=>file.WriteEncodedTile(tile,bytes,count));
 internal bool WriteDirectory() => Timed("Encode",()=>file.WriteDirectory());
 internal FieldValue[]? GetField(TiffTag tag) => Wrap(Timed("MetadataDirectory",()=>file.GetField((M.TiffTag)tag)),tag);
 internal FieldValue[]? GetFieldDefaulted(TiffTag tag) => Wrap(Timed("MetadataDirectory",()=>file.GetFieldDefaulted((M.TiffTag)tag)),tag);
 // libtiff.net stores ASCII fields as byte[]; preserve its string conversion rather than object.ToString().
 // Numeric/palette/raw values keep their original representation.
 private static FieldValue[]? Wrap(M.FieldValue[]? values,TiffTag tag)=>values?.Select(value=>
  new FieldValue(tag==TiffTag.IMAGEDESCRIPTION ? value.ToString() : value.Value)).ToArray();
 internal bool SetField(TiffTag tag,params object[] values) => Timed("MetadataDirectory",()=>file.SetField((M.TiffTag)tag,values));
 internal void MergeFieldInfo(TiffFieldInfo[] info,int count)
 { var fields=info.Select(f=>new M.TiffFieldInfo((M.TiffTag)f.Tag,f.ReadCount,f.WriteCount,(M.TiffType)f.Type,(short)f.Bit,f.Changeable,f.PassCount,f.Name)).ToArray(); Library(()=>file.MergeFieldInfo(fields,count)); }
 public void Dispose()=>Library(file.Dispose);
 internal static void EncodeDeflateTile(Stream output,byte[] pixels,int bits,int channels,int tileSize)
 {
  using var timing=TiffDiagnostics.Measure("Encode");
  var codec=Library(()=>new System.IO.Compression.ZLibStream(output,System.IO.Compression.CompressionLevel.Fastest,leaveOpen:true),"DotNetZlib");
  try { Library(()=>codec.Write(pixels),"DotNetZlib"); } finally { Library(codec.Dispose,"DotNetZlib"); }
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
