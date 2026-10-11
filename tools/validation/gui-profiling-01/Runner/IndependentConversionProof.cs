using System.Diagnostics;
using System.IO;
using System.Text.Json;

internal static class IndependentConversionProof
{
    internal static async Task<object> Verify(string package,string source,string output,bool all,int pages,string directory)
    {
        string executable=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","ConversionOracle","ConversionOracle.exe"));
        if(!File.Exists(executable))throw new FileNotFoundException("Bundled independent conversion oracle required",executable);
        string receipt=Path.Combine(directory,"independent-stored-data.json"),reference=Path.Combine(directory,"independent-render-reference.pdf");
        using var process=new Process{StartInfo=new(executable){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true}};
        foreach(string value in new[]{source,output,all?"all":"selected",receipt,reference})process.StartInfo.ArgumentList.Add(value);
        var watch=Stopwatch.StartNew();process.Start();using var job=new OwnedJob(process);var resources=new OwnedResourceProbe(job,process.SessionId,50);
        var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
        string? primary=null;
        try{await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(120));if(process.ExitCode!=0)throw new InvalidDataException("IndependentStoredDataProofFailed; see independent-stored-data.json");}
        catch(Exception error){primary=error.GetType().Name+":"+error.Message;throw;}
        finally{
            if(!process.HasExited){job.Dispose();await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));}
            resources.Dispose();
            File.WriteAllText(Path.Combine(directory,"independent-reference-stdout.txt"),await stdout.WaitAsync(TimeSpan.FromSeconds(5)));File.WriteAllText(Path.Combine(directory,"independent-reference-stderr.txt"),await stderr.WaitAsync(TimeSpan.FromSeconds(5)));
            File.WriteAllText(Path.Combine(directory,"independent-reference-cleanup.json"),JsonSerializer.Serialize(new{Primary=primary,OwnedPrimaryExited=process.HasExited,Pid=process.Id,StartTicks=process.StartTime.ToUniversalTime().Ticks,process.SessionId,Resources=resources.Receipt()},new JsonSerializerOptions{WriteIndented=true}));
        }
        using var stored=JsonDocument.Parse(File.ReadAllText(receipt));if(stored.RootElement.GetProperty("Status").GetString()!="PASS")throw new InvalidDataException("IndependentStoredDataNotPassed");
        double referenceMilliseconds=watch.Elapsed.TotalMilliseconds;watch.Restart();
        var expected=await ContentFrameProbe.Read(package,reference,pages,"PDF");var actual=await ContentFrameProbe.Read(package,output,pages,"PDF");
        var comparison=RenderedReferenceComparison.Compare(expected.Width,expected.Height,expected.RawPixels,actual.Width,actual.Height,actual.RawPixels);
        var result=new{StoredData=stored.RootElement.Clone(),RenderedReference=expected,RenderedOutput=actual,Comparison=comparison,ReferenceMilliseconds=referenceMilliseconds,RenderComparisonMilliseconds=watch.Elapsed.TotalMilliseconds,
            Reference="Independent WIC source samples -> lossless RGB reference with the admitted single/banded physical representation; both reference and actual PDF rendered by the exact same published worker/dimensions. Fixed max channel delta1; no differing geometry, alpha, omitted pixels or edge mask. Stored-data tolerance0 independently detects gray bias1. Single-image-vs-bands renderer phase difference is separately reproduced without the product writer; original failures retained.",
            Scope="All selected stored pages; first rendered page only. Common renderer consistency, not independent PDF renderer or actual displayed-WPF proof."};
        File.WriteAllText(Path.Combine(directory,"independent-conversion.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
        if(!comparison.Passed)throw new InvalidDataException("AlignedIndependentReferenceRenderMismatch; see independent-conversion.json");
        return result;
    }
}
internal sealed record RenderedComparison(bool Passed,bool GeometryMatches,long DifferentBeyondTolerance,int MaxChannelDelta,int FixedChannelTolerance=1);
internal static class RenderedReferenceComparison
{
    internal static int SelfTest(){
        const int w=32,h=24;var original=new byte[w*h*4];for(int y=0;y<h;y++)for(int x=0;x<w;x++){int p=(y*w+x)*4;original[p]=original[p+1]=original[p+2]=(byte)(x==11?0:90+y*3);original[p+3]=255;}
        foreach(string kind in new[]{"identity","quantization-one","gray-bias-two","blank","lost-stroke","shift","alpha","geometry"}){
            var pixels=(byte[])original.Clone();for(int p=0;p<pixels.Length;p+=4){for(int c=0;c<3;c++){if(kind=="quantization-one")pixels[p+c]++;if(kind=="gray-bias-two")pixels[p+c]+=2;if(kind=="blank")pixels[p+c]=255;if(kind=="lost-stroke"&&(p/4)%w==11)pixels[p+c]=120;}if(kind=="alpha")pixels[p+3]=254;}
            if(kind=="shift")Array.Copy(original,0,pixels,4,pixels.Length-4);
            var result=Compare(w,h,original,kind=="geometry"?w-1:w,h,pixels);if(result.Passed!=(kind is "identity" or "quantization-one"))throw new Exception("Aligned render negative control failed:"+kind);
        }
        Console.WriteLine("PASS aligned render geometry/gray-bias-two/blank/lost-stroke/shift/alpha negatives; delta1 explicitly admitted, stored-data oracle independently rejects gray bias1");return 0;
    }
    internal static RenderedComparison Compare(int width,int height,byte[] expected,int actualWidth,int actualHeight,byte[] actual){
        bool geometry=width==actualWidth&&height==actualHeight&&expected.Length==actual.Length&&expected.Length==checked(width*height*4);
        if(!geometry)return new(false,false,0,0);
        long different=0;int maximum=0;for(int p=0;p<expected.Length;p+=4){bool bad=expected[p+3]!=255||actual[p+3]!=255;for(int c=0;c<3;c++){int delta=Math.Abs(expected[p+c]-actual[p+c]);maximum=Math.Max(maximum,delta);bad|=delta>1;}if(bad)different++;}
        return new(different==0,true,different,maximum);
    }
}
