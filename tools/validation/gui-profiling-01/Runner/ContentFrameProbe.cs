using System.IO;
using System.Diagnostics;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

internal sealed record ContentFrameReceipt(int PageCount,int Width,int Height,string PixelsSha256,int[] Samples,JsonElement? NativeGeometry,object OwnedResources,[property:System.Text.Json.Serialization.JsonIgnore]byte[] RawPixels);
internal static class ContentFrameProbe
{
    internal static async Task<ContentFrameReceipt> Read(string package,string source,int expectedPages,string format,int maxWidth=512,int maxHeight=512)
    {
        if(maxWidth is <1 or >512||maxHeight is <1 or >512)throw new ArgumentOutOfRangeException("Bounded content frame dimensions");
        format=format=="TIFF"?"TIF":format;
        using var process=new Process{StartInfo=new(Path.Combine(package,"ImagingWorker","DocView.Imaging.Worker.exe")){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true}};
        process.StartInfo.ArgumentList.Add("--render-once-stdio");
        process.Start();using var job=new OwnedJob(process);
        var resources=new OwnedResourceProbe(job,process.SessionId,25);bool stopped=false;
        try{
        var stderr=process.StandardError.ReadToEndAsync();
        byte[] request=JsonSerializer.SerializeToUtf8Bytes(new{FilePath=source,PageIndex=0,MaxWidth=maxWidth,MaxHeight=maxHeight,QuarterTurns=0,ExpectedBytes=new FileInfo(source).Length,ExpectedFormat=format,ExpectedPages=expectedPages,ProbeOnly=false,Color=0});
        byte[] prefix=new byte[4];BinaryPrimitives.WriteInt32LittleEndian(prefix,request.Length);
        await process.StandardInput.BaseStream.WriteAsync(prefix);await process.StandardInput.BaseStream.WriteAsync(request);process.StandardInput.Close();
        var stream=process.StandardOutput.BaseStream;
        await stream.ReadExactlyAsync(prefix).AsTask().WaitAsync(TimeSpan.FromSeconds(30));
        int headerLength=BinaryPrimitives.ReadInt32LittleEndian(prefix);if(headerLength is <1 or >65536)throw new InvalidDataException("ContentProbeHeaderBound");
        byte[] header=new byte[headerLength];await stream.ReadExactlyAsync(header).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        using var json=JsonDocument.Parse(header);var reply=json.RootElement;
        if(reply.GetProperty("Error").ValueKind!=JsonValueKind.Null)throw new InvalidDataException("ContentProbe:"+reply.GetProperty("Error").GetString());
        int width=reply.GetProperty("Width").GetInt32(),height=reply.GetProperty("Height").GetInt32(),bytes=reply.GetProperty("ByteCount").GetInt32(),pages=reply.GetProperty("PageCount").GetInt32();
        if(width is <1 or >512||height is <1 or >512||bytes!=checked(width*height*4)||pages!=expectedPages)throw new InvalidDataException("ContentProbeGeometryOrPageCountMismatch");
        byte[] pixels=new byte[bytes];await stream.ReadExactlyAsync(pixels).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));if(process.ExitCode!=0)throw new InvalidOperationException("ContentProbeWorkerExit");
        var samples=new List<int>();foreach(double y in new[]{.1,.5,.9})foreach(double x in new[]{.1,.5,.9}){int offset=((int)((height-1)*y)*width+(int)((width-1)*x))*4;for(int channel=0;channel<3;channel++)samples.Add(pixels[offset+channel]);}
        resources.Dispose();stopped=true;
        return new(pages,width,height,Convert.ToHexString(SHA256.HashData(pixels)),samples.ToArray(),reply.TryGetProperty("StampView",out var geometry)?geometry.Clone():null,resources.Receipt(),pixels);
        }finally{if(!stopped)resources.Dispose();}
    }
}
