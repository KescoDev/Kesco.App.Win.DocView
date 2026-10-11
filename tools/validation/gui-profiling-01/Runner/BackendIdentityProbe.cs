using System.IO;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

internal static class BackendIdentityProbe
{
    internal static async Task<int> Run(string package,string receiptPath)
    {
        string executable=Path.Combine(package,"ImagingWorker","DocView.Imaging.Worker.exe");
        string? actual=null;string reason="";JsonElement? identity=null;
        using var process=new Process{StartInfo=new(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)!,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,CreateNoWindow=true}};
        process.StartInfo.ArgumentList.Add("--tiff-backend-v1-stdio");
        try{
            process.Start();using var job=new OwnedJob(process);process.StandardInput.Close();
            var stderr=process.StandardError.ReadToEndAsync();var stream=process.StandardOutput.BaseStream;byte[] prefix=new byte[4];
            await stream.ReadExactlyAsync(prefix).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            int size=BinaryPrimitives.ReadInt32LittleEndian(prefix);if(size<=0||size>8192)throw new InvalidDataException("Backend identity frame length invalid");
            byte[] json=new byte[size];await stream.ReadExactlyAsync(json).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            if(process.ExitCode!=0)throw new InvalidOperationException("Backend identity probe failed");
            using var document=JsonDocument.Parse(json);identity=document.RootElement.Clone();actual=identity.Value.GetProperty("Backend").GetString();
            if(actual is not ("Managed" or "Native"))throw new InvalidDataException("Unknown compiled implementation identity");
        }catch(Exception e){actual=null;identity=null;reason=e.GetType().Name;}
        finally{try{if(process.Id>0&&!process.HasExited){process.Kill();process.WaitForExit(5000);}}catch{}}
        string hash=File.Exists(executable)?Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable))):"";
        File.WriteAllText(receiptPath,JsonSerializer.Serialize(new{Known=actual is not null,Actual=actual,Identity=identity,WorkerExecutableSha256=hash,UnknownReason=reason,Probe="Actual executable binary stdio identity outside GUI timing; GUI worker identity requires own process hash and correlated runtime events"}));
        return actual is null?1:0;
    }
}
