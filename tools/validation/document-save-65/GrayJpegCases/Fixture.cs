using System.Buffers.Binary;
using BitMiracle.LibTiff.Classic;

internal static class Fixture
{
 internal static string Author(string root,bool truncated)
 {
  string path=Path.Combine(root,truncated?"DOCVIEW-TEST-v1-gray-truncated.tif":"DOCVIEW-TEST-v1-gray-good.tif");
  using(var tiff=Tiff.Open(path,"w")!)
  {
   tiff.SetField(TiffTag.IMAGEWIDTH,17);tiff.SetField(TiffTag.IMAGELENGTH,19);tiff.SetField(TiffTag.BITSPERSAMPLE,8);tiff.SetField(TiffTag.SAMPLESPERPIXEL,1);tiff.SetField(TiffTag.PHOTOMETRIC,Photometric.MINISBLACK);tiff.SetField(TiffTag.PLANARCONFIG,PlanarConfig.CONTIG);tiff.SetField(TiffTag.COMPRESSION,Compression.JPEG);tiff.SetField(TiffTag.JPEGQUALITY,95);tiff.SetField(TiffTag.ROWSPERSTRIP,8);tiff.SetField(TiffTag.ORIENTATION,Orientation.TOPLEFT);tiff.SetField(TiffTag.XRESOLUTION,300d);tiff.SetField(TiffTag.YRESOLUTION,200d);tiff.SetField(TiffTag.RESOLUTIONUNIT,ResUnit.INCH);
   for(int strip=0;strip<3;strip++){int rows=Math.Min(8,19-strip*8);var pixels=Enumerable.Range(0,rows*17).Select(i=>(byte)(20+i%17*7+(strip*8+i/17)*3)).ToArray();if(tiff.WriteEncodedStrip(strip,pixels,pixels.Length)!=pixels.Length)throw new InvalidDataException("Authored JPEG strip failed.");}if(!tiff.WriteDirectory())throw new InvalidDataException("Authored directory failed.");
  }
  foreach(ushort tag in new ushort[]{529,530,531,532})Remove(path,tag);
  var b=File.ReadAllBytes(path);BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(Entry(b,262)+8),2);
  if(truncated)
  {
   var offsets=Values(b,273);var counts=Values(b,279);int start=(int)offsets[^1],end=start+(int)counts[^1],position=start+2,sos=-1;
   while(position<end-4){if(b[position++]!=255)throw new InvalidDataException("Authored JPEG header.");while(b[position]==255)position++;int marker=b[position++],size=b[position]*256+b[position+1];if(marker==218){sos=position+size;break;}position+=size;}
   if(sos<0)throw new InvalidDataException("Authored SOS missing.");b[sos+1]=255;b[sos+2]=217;int e=Entry(b,279),sizeOf=U16(b,e+2)==3?2:4,at=(int)U32(b,e+8)+2*sizeOf;uint count=(uint)(sos+3-start);
   if(sizeOf==2)BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at),(ushort)count);else BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at),count);
  }
  File.WriteAllBytes(path,b);return path;
 }
 private static void Remove(string path,ushort tag){byte[] b=File.ReadAllBytes(path);int offset=(int)U32(b,4),count=U16(b,offset),ordinal=Enumerable.Range(0,count).FirstOrDefault(i=>U16(b,offset+2+i*12)==tag,-1);if(ordinal<0)return;int e=offset+2+12*ordinal;uint next=U32(b,offset+2+12*count);Buffer.BlockCopy(b,e+12,b,e,(count-ordinal-1)*12);BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(offset),(ushort)(count-1));BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(offset+2+12*(count-1)),next);File.WriteAllBytes(path,b);}
 private static int Entry(byte[] b,ushort tag){int offset=(int)U32(b,4);return Enumerable.Range(0,U16(b,offset)).Select(i=>offset+2+i*12).Single(e=>U16(b,e)==tag);}
 private static uint[] Values(byte[] b,ushort tag){int e=Entry(b,tag),count=(int)U32(b,e+4),size=U16(b,e+2)==3?2:4,pos=count*size<=4?e+8:(int)U32(b,e+8);return Enumerable.Range(0,count).Select(i=>size==2?(uint)U16(b,pos+i*2):U32(b,pos+i*4)).ToArray();}
 private static ushort U16(byte[] b,int p)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p));private static uint U32(byte[] b,int p)=>BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p));
}
