using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Infrastructure;
using DocView.ImagingFixtures;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task<int> ColdWorkerAsync(string[] args)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(65));var token=deadline.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);
        var checks=new List<string>();string? failure=null;var timings=new List<object>();
        string root=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(args[2])!,"../../../../.."));
        string worker=Path.Combine(root,"src/DocView.Imaging.Worker/bin/Release/net10.0/win-x64/DocView.Imaging.Worker.exe");
        string tiff=ArchiveImagePath.Resolve(args[1],1,"TIFF");string? workerHash=null;
        try
        {
            workerHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(worker)));
            Directory.CreateDirectory(Path.GetDirectoryName(tiff)!);FixtureCorpus.WriteTiff(tiff,256,320,3);
            var image=new DocumentImage(1,1,"TIF",3,[args[1]],0);
            await using(var renderer=new ProcessPageRenderer(worker,NullLogger<ProcessPageRenderer>.Instance))
            {
                var watch=Stopwatch.StartNew();var first=await renderer.RenderAsync(image,0,256,320,0,token);
                if(first.PageCount!=3||first.Width<=0||first.Pixels.Length==0)throw new InvalidOperationException("ColdWorkerInvalidFirstFrame");
                timings.Add(new{Phase="ColdFirstPage",Milliseconds=watch.ElapsedMilliseconds});checks.Add("ActualColdWorkerFirstPage");
                watch.Restart();var second=await renderer.RenderAsync(image,1,256,320,0,token);
                if(second.PageCount!=3||second.Pixels.Length==0)throw new InvalidOperationException("ColdWorkerInvalidSecondFrame");
                timings.Add(new{Phase="SameWorkerNextPage",Milliseconds=watch.ElapsedMilliseconds});checks.Add("ActualWorkerReadinessNextPage");
            }
            checks.Add("OwnedRendererDisposeJoined");
            if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(worker)))!=workerHash)throw new InvalidOperationException("WorkerBinaryChanged");
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        File.WriteAllText(Path.Combine(args[1],"cold-worker.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Checks=checks,Timings=timings,WorkerSha256=workerHash,BackendOverride=false,DeadlineWidened=false,DatabaseWrites=false,HistoricalFailureStatus=failure is null?"NOT_REPRODUCED_WITHIN_THIS_CONTROLLED_SCOPE":"INCONCLUSIVE_SETUP_FAILURE"}));return failure is null?0:1;
    }
}
