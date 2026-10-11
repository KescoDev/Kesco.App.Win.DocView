using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Independent render reference: original WIC samples, one lossless image per page.
// No product writer, geometry helper, PDFium or libtiff call is used here.
internal static class ReferencePdfWriter
{
    internal static void Write(string source,string destination,bool all)
    {
        using var input=File.OpenRead(source);
        var decoder=new TiffBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);
        int count=all?decoder.Frames.Count:1;
        using var file=new FileStream(destination,FileMode.CreateNew);
        var offsets=new SortedDictionary<int,long>();
        void Text(string text)=>file.Write(Encoding.ASCII.GetBytes(text));
        void Start(int id){offsets.Add(id,file.Position);Text(id+" 0 obj\n");}
        void Obj(int id,string body){Start(id);Text(body+"\nendobj\n");}
        string N(double n)=>n.ToString("0.#########",CultureInfo.InvariantCulture);
        Text("%PDF-1.4\n");Obj(1,"<< /Type /Catalog /Pages 2 0 R >>");
        Obj(2,"<< /Type /Pages /Count "+count+" /Kids ["+string.Join(" ",Enumerable.Range(0,count).Select(i=>(3+i*3)+" 0 R"))+"] >>");
        for(int index=0;index<count;index++){
            var frame=decoder.Frames[index];int w=frame.PixelWidth,h=frame.PixelHeight,id=3+index*3;
            if((long)w*h>32_000_000)throw new NotSupportedException("ReferencePageBudget");
            double pw=w*72d/frame.DpiX,ph=h*72d/frame.DpiY;
            var converted=new FormatConvertedBitmap(frame,PixelFormats.Rgb24,null,0);byte[] row=new byte[checked(w*3)];
            using var encoded=new MemoryStream();
            using(var compressor=new ZLibStream(encoded,CompressionLevel.Fastest,true))for(int y=0;y<h;y++){converted.CopyPixels(new Int32Rect(0,y,w,1),row,row.Length,0);compressor.Write(row);}
            string draw=$"q {N(pw)} 0 0 {N(ph)} 0 0 cm /Source Do Q\n";
            Obj(id,$"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(pw)} {N(ph)}] /CropBox [0 0 {N(pw)} {N(ph)}] /Resources << /XObject << /Source {id+2} 0 R >> >> /Contents {id+1} 0 R >>");
            Obj(id+1,"<< /Length "+Encoding.ASCII.GetByteCount(draw)+" >>\nstream\n"+draw+"endstream");
            Start(id+2);Text($"<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /BitsPerComponent 8 /ColorSpace /DeviceRGB /Interpolate false /Filter /FlateDecode /Length {encoded.Length} >>\nstream\n");encoded.Position=0;encoded.CopyTo(file);Text("\nendstream\nendobj\n");
            if(file.Length>1_073_741_824)throw new NotSupportedException("IndependentReferenceFileBudget");
        }
        long xref=file.Position;int size=3+count*3;Text("xref\n0 "+size+"\n0000000000 65535 f \n");foreach(var pair in offsets)Text(pair.Value.ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Text("trailer\n<< /Size "+size+" /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
    }
}
