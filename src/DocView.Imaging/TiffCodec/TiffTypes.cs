namespace DocView.Imaging.TiffCodec;

// Only tags/types used by DocView's existing codec consumers, not a public libtiff binding.
internal enum TiffTag { SUBFILETYPE=254, IMAGEWIDTH=256, IMAGELENGTH=257, BITSPERSAMPLE=258, COMPRESSION=259,
 PHOTOMETRIC=262, IMAGEDESCRIPTION=270, ORIENTATION=274, SAMPLESPERPIXEL=277, ROWSPERSTRIP=278,
 XRESOLUTION=282, YRESOLUTION=283, PLANARCONFIG=284, RESOLUTIONUNIT=296, PAGENUMBER=297, COLORMAP=320,
 TILEWIDTH=322, TILELENGTH=323, EXTRASAMPLES=338, SAMPLEFORMAT=339 }
internal enum Compression { ADOBE_DEFLATE=8 }
internal enum Orientation { TOPLEFT=1 }
internal enum Photometric { MINISWHITE=0, MINISBLACK=1, RGB=2, PALETTE=3 }
internal enum PlanarConfig { CONTIG=1 }
internal enum SampleFormat { UINT=1 }
internal enum ResUnit { INCH=2 }
internal enum FileType { PAGE=2 }
internal enum TiffType { BYTE=1 }
internal enum FieldBit { Custom=65 }
internal sealed record TiffFieldInfo(TiffTag Tag, short ReadCount, short WriteCount, TiffType Type,
 FieldBit Bit, bool Changeable, bool PassCount, string Name);
internal readonly record struct FieldValue(object Value)
{
 internal int ToInt() => Value is uint u ? unchecked((int)u) : Convert.ToInt32(Value);
 internal double ToDouble() => Convert.ToDouble(Value);
 internal ushort[] ToUShortArray() => (ushort[])Value;
 public override string ToString() => Convert.ToString(Value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
}
internal class TiffStream
{
 public virtual int Read(object data, byte[] buffer, int offset, int count) => ((Stream)data).Read(buffer,offset,count);
 public virtual void Write(object data, byte[] buffer, int offset, int count) => ((Stream)data).Write(buffer,offset,count);
 public virtual long Seek(object data, long offset, SeekOrigin origin) => ((Stream)data).Seek(offset,origin);
 public virtual long Size(object data) => ((Stream)data).Length;
 public virtual void Close(object data) => ((Stream)data).Dispose();
}
