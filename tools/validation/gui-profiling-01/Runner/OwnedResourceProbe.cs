using System.IO;
using System.Diagnostics;

sealed class OwnedResourceProbe : IDisposable
{
    readonly CancellationTokenSource stop=new();
    readonly Task task;
    readonly Dictionary<string,ResourceObservation> observations=[];
    int unavailable;
    readonly OwnedJob job;
    internal OwnedResourceProbe(OwnedJob job,int session,int intervalMs=250)
    {
        if(intervalMs is <10 or >1000)throw new ArgumentOutOfRangeException(nameof(intervalMs));sampleInterval=intervalMs;
        this.job=job;
        task=Task.Run(async()=>{
            while(!stop.IsCancellationRequested){
                try{
                    foreach(var identity in job.Snapshot()){
                        try{
                            using var p=Process.GetProcessById(identity.Id);
                            if(p.HasExited||p.SessionId!=session||p.StartTime.ToUniversalTime().Ticks!=identity.StartUtcTicks)continue;
                            string key=identity.Id+"/"+identity.StartUtcTicks;
                            double cpu=p.TotalProcessorTime.TotalMilliseconds;long peak=p.PeakWorkingSet64;int handles=p.HandleCount;
                            if(!observations.TryGetValue(key,out var row)){
                                observations[key]=row=new(identity.Id,identity.StartUtcTicks,p.ProcessName,cpu);
                                if(p.ProcessName=="DocView.Imaging.Worker")try{string path=p.MainModule?.FileName??throw new InvalidOperationException();using var stream=File.OpenRead(path);row.ExecutableSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));}catch(Exception e){row.IdentityUnknownReason=e.GetType().Name;}
                            }
                            row.Samples++;row.LastCpuMilliseconds=cpu;
                            row.PeakWorkingSetBytes=Math.Max(row.PeakWorkingSetBytes,peak);
                            row.PeakHandles=Math.Max(row.PeakHandles,handles);
                        }catch{Interlocked.Increment(ref unavailable);}
                    }
                }catch{Interlocked.Increment(ref unavailable);}
                try{await Task.Delay(intervalMs,stop.Token);}catch(OperationCanceledException){break;}
            }
        });
    }
    readonly int sampleInterval;
    internal object Receipt()=>new{SampleIntervalMs=sampleInterval,UnavailableObservations=unavailable,UnavailableJobIdentityObservations=job.UnavailableIdentityObservations,JobAccounting=job.Accounting(),Scope="Owned job members only; sampled CPU delta excludes work before first sample; observed peaks may miss short-lived children; not codec CPU; first worker observation includes executable hashing overhead",Processes=observations.Values.ToArray()};
    public void Dispose(){stop.Cancel();if(!task.Wait(5000))throw new TimeoutException("Owned resource probe did not stop");stop.Dispose();}
}
sealed class ResourceObservation(int id,long start,string name,double firstCpu)
{
    public int Id {get;}=id;
    public long StartUtcTicks {get;}=start;
    public string Name {get;}=name;
    public int Samples {get;set;}
    public string? ExecutableSha256 {get;set;}
    public string? IdentityUnknownReason {get;set;}
    public double FirstCpuMilliseconds {get;}=firstCpu;
    public double LastCpuMilliseconds {get;set;}=firstCpu;
    public double ObservedCpuMilliseconds=>LastCpuMilliseconds-FirstCpuMilliseconds;
    public long PeakWorkingSetBytes {get;set;}
    public int PeakHandles {get;set;}
}
