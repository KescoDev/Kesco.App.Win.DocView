using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

internal static class ExternalSourceProof
{
    internal static async Task<int> Run(string executable,string directory,string worker){
        Directory.CreateDirectory(directory);string? primary=null;bool exited=false;object? resourcesReceipt=null;
        using var process=new Process{StartInfo=new(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}};
        string workerHash=Hash(worker);foreach(string value in new[]{directory,worker,workerHash})process.StartInfo.ArgumentList.Add(value);
        process.Start();long start=process.StartTime.ToUniversalTime().Ticks;using var job=new OwnedJob(process);var resources=new OwnedResourceProbe(job,process.SessionId,50);
        var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
        try{await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(130));exited=true;if(process.ExitCode!=0)throw new InvalidOperationException("SourceProofExit:"+process.ExitCode);return 0;}
        catch(Exception error){primary=error.ToString();return 1;}
        finally{
            if(!process.HasExited){job.Dispose();await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));}
            exited=process.HasExited;resources.Dispose();resourcesReceipt=resources.Receipt();
            File.WriteAllText(Path.Combine(directory,"host-stdout.txt"),await stdout.WaitAsync(TimeSpan.FromSeconds(5)));File.WriteAllText(Path.Combine(directory,"host-stderr.txt"),await stderr.WaitAsync(TimeSpan.FromSeconds(5)));
            File.WriteAllText(Path.Combine(directory,"owned-proof.json"),JsonSerializer.Serialize(new{Primary=primary,OwnedPrimaryExited=exited,Pid=process.Id,StartTicks=start,ExecutableSha256=Hash(executable),WorkerSha256=workerHash,Resources=resourcesReceipt},new JsonSerializerOptions{WriteIndented=true}));
        }
    }
    static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file));}
}
