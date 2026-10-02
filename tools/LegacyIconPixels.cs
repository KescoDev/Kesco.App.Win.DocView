using System;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>Offline, closed-format pixel extraction for the pinned MainForm ImageList payload.</summary>
/// <remarks>Reads only literal NRBF metadata and one primitive byte array; never resolves or instantiates
/// serialized types. Rejects every other record shape. Not a general NRBF deserializer. The calling import
/// script pins source hashes. No WinForms, System.Drawing, native ImageList handles or BinaryFormatter.</remarks>
public static class DocViewLegacyIconPixels
{
    private static void Require(bool value) { if(!value)throw new InvalidDataException("Unexpected pinned icon format."); }
    private static string Text(BinaryReader reader)
    {
        int size=0,shift=0;byte value;
        do{Require(shift<14);value=reader.ReadByte();size|=(value&127)<<shift;shift+=7;}while((value&128)!=0);
        Require(size<=256&&reader.BaseStream.Length-reader.BaseStream.Position>=size);
        return new UTF8Encoding(false,true).GetString(reader.ReadBytes(size));
    }
    /// <summary>Extracts the known primitive array after checking the entire closed envelope and terminator.</summary>
    public static byte[] Payload(byte[] input)
    {
        Require(input.Length<=65536);
        using(var stream=new MemoryStream(input,false))using(var reader=new BinaryReader(stream))
        {
            Require(reader.ReadByte()==0&&reader.ReadInt32()==1&&reader.ReadInt32()==-1&&reader.ReadInt32()==1&&reader.ReadInt32()==0);
            Require(reader.ReadByte()==12&&reader.ReadInt32()==2);
            Require(Text(reader)=="System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
            Require(reader.ReadByte()==5&&reader.ReadInt32()==1&&Text(reader)=="System.Windows.Forms.ImageListStreamer"&&reader.ReadInt32()==1&&Text(reader)=="Data");
            Require(reader.ReadByte()==7&&reader.ReadByte()==2&&reader.ReadInt32()==2);
            Require(reader.ReadByte()==9&&reader.ReadInt32()==3&&reader.ReadByte()==15&&reader.ReadInt32()==3);
            int size=reader.ReadInt32();Require(reader.ReadByte()==2&&size>=4&&size<=32768&&stream.Length-stream.Position==size+1);
            byte[] result=reader.ReadBytes(size);Require(reader.ReadByte()==11&&stream.Position==stream.Length);return result;
        }
    }
    private static byte[] Expand(byte[] input)
    {
        Require(input.Length>=4&&input[0]==77&&input[1]==83&&input[2]==70&&input[3]==116&&(input.Length-4)%2==0);
        using(var output=new MemoryStream())
        {
            for(int i=4;i<input.Length;i+=2)
            {Require(input[i]>0&&output.Length+input[i]<=1048576);for(int n=0;n<input[i];n++)output.WriteByte(input[i+1]);}
            return output.ToArray();
        }
    }
    private sealed class Plane
    {
        public int Start,Width,Height,Bits,Stride,Pixels,End;
        public Plane(byte[] bytes,int start,int bits)
        {
            Require(start>=0&&start+54<=bytes.Length&&bytes[start]==66&&bytes[start+1]==77);
            Require(BitConverter.ToInt32(bytes,start+14)==40&&BitConverter.ToInt16(bytes,start+26)==1&&BitConverter.ToInt32(bytes,start+30)==0);
            Start=start;Width=BitConverter.ToInt32(bytes,start+18);Height=BitConverter.ToInt32(bytes,start+22);Bits=BitConverter.ToInt16(bytes,start+28);
            Require(Width==64&&Height==208&&Bits==bits);
            Stride=((Width*bits+31)/32)*4;Pixels=start+BitConverter.ToInt32(bytes,start+10);End=Pixels+Stride*Height;
            Require(Pixels==start+54+(bits==8?1024:8)&&End<=bytes.Length);
        }
        public int At(int x,int y) {return Pixels+(Height-1-y)*Stride+(x*Bits)/8;}
    }
    /// <summary>Exports 48 exact 16x16 icons, preserving the separate ImageList transparency mask.</summary>
    public static void Export(byte[] payload,string directory)
    {
        byte[] bytes=Expand(payload);
        Require(bytes.Length>=28&&bytes[0]==73&&bytes[1]==76&&BitConverter.ToInt16(bytes,4)==48&&BitConverter.ToInt16(bytes,10)==16&&BitConverter.ToInt16(bytes,12)==16);
        var color=new Plane(bytes,28,8);var mask=new Plane(bytes,color.End,1);Require(mask.End==bytes.Length);
        for(int index=0;index<48;index++)
        {
            byte[] pixels=new byte[16*16*4];
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)
            {
                int sx=(index%4)*16+x,sy=(index/4)*16+y,source=28+54+bytes[color.At(sx,sy)]*4,target=(y*16+x)*4;
                pixels[target]=bytes[source];pixels[target+1]=bytes[source+1];pixels[target+2]=bytes[source+2];
                pixels[target+3]=(bytes[mask.At(sx,sy)]&(128>>(sx%8)))!=0?(byte)0:(byte)255;
            }
            var bitmap=BitmapSource.Create(16,16,96,96,PixelFormats.Bgra32,null,pixels,64);bitmap.Freeze();
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=File.Create(Path.Combine(directory,"toolbar-"+index.ToString("D2")+".png")))encoder.Save(stream);
        }
    }
    /// <summary>Validates genuine small PNG bytes even when legacy files use a misleading .bmp extension.</summary>
    public static void ValidatePng(byte[] bytes)
    {
        Require(bytes.Length<=65536&&bytes.Length>=24&&bytes[0]==137&&bytes[1]==80&&bytes[2]==78&&bytes[3]==71);
        using(var stream=new MemoryStream(bytes,false))
        {
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
            Require(decoder.Frames.Count==1&&decoder.Frames[0].PixelWidth==16&&decoder.Frames[0].PixelHeight==16);
        }
    }
}
