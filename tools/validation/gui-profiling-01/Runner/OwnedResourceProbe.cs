using System.Diagnostics;

sealed class OwnedResourceProbe : IDisposable
{
    readonly CancellationTokenSource stop=new();
    readonly Task task;
    readonly Dictionary<string,ResourceObservation> observations=[];
    int unavailable;
    internal OwnedResourceProbe(OwnedJob job,int session)
    {
        task=Task.Run(async()=>{
            while(!stop.IsCancellationRequested){
                try{
                    foreach(var identity in job.Snapshot()){
                        try{
                            using var p=Process.GetProcessById(identity.Id);
                            if(p.HasExited||p.SessionId!=session||p.StartTime.ToUniversalTime().Ticks!=identity.StartUtcTicks)continue;
                            string key=identity.Id+"/"+identity.StartUtcTicks;
                            double cpu=p.TotalProcessorTime.TotalMilliseconds;long peak=p.PeakWorkingSet64;int handles=p.HandleCount;
                            if(!observations.TryGetValue(key,out var row))observations[key]=row=new(identity.Id,identity.StartUtcTicks,p.ProcessName,cpu);
                            row.Samples++;row.LastCpuMilliseconds=cpu;
                            row.PeakWorkingSetBytes=Math.Max(row.PeakWorkingSetBytes,peak);
                            row.PeakHandles=Math.Max(row.PeakHandles,handles);
                        }catch{Interlocked.Increment(ref unavailable);}
                    }
                }catch{Interlocked.Increment(ref unavailable);}
                try{await Task.Delay(250,stop.Token);}catch(OperationCanceledException){break;}
            }
        });
    }
    internal object Receipt()=>new{SampleIntervalMs=250,UnavailableObservations=unavailable,Scope="Owned job members only; sampled CPU delta excludes work before first sample; observed peaks may miss short-lived children; not codec CPU",Processes=observations.Values.ToArray()};
    public void Dispose(){stop.Cancel();if(!task.Wait(5000))throw new TimeoutException("Owned resource probe did not stop");stop.Dispose();}
}
sealed class ResourceObservation(int id,long start,string name,double firstCpu)
{
    public int Id {get;}=id;
    public long StartUtcTicks {get;}=start;
    public string Name {get;}=name;
    public int Samples {get;set;}
    public double FirstCpuMilliseconds {get;}=firstCpu;
    public double LastCpuMilliseconds {get;set;}=firstCpu;
    public double ObservedCpuMilliseconds=>LastCpuMilliseconds-FirstCpuMilliseconds;
    public long PeakWorkingSetBytes {get;set;}
    public int PeakHandles {get;set;}
}
