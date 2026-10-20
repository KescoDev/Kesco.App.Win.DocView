using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentPreview
{
    private readonly object mainSync = new();
    private readonly Dictionary<(DocumentReadContext Context,int Document),MainLoad> mainLoads=[];
    private readonly List<Task> retiringMainLoads=[];
    public void InvalidateDisplay(DocumentReadContext context,int document)
    {
        MainLoad? entry;
        lock(mainSync) {
            if(!mainLoads.Remove((context,document),out entry)) return;
            retiringMainLoads.RemoveAll(x=>x.IsCompleted);
            retiringMainLoads.Add(DrainMainAsync(entry));
        }
        try { entry.Cancellation.Cancel(); }
        finally { entry.CancellationIssued.TrySetResult(); }
    }
    private static async Task DrainMainAsync(MainLoad entry)
    {
        await entry.Started.Task.ConfigureAwait(false); await entry.Preparation.ConfigureAwait(false);
        await entry.CancellationIssued.Task.ConfigureAwait(false); entry.Cancellation.Dispose();
    }
    public async Task DrainInvalidatedAsync()
    { Task[] tasks; lock(mainSync) tasks=retiringMainLoads.ToArray(); await Task.WhenAll(tasks).ConfigureAwait(false); }
    private async Task<MainLoad> PreparedMainImageAsync(DocumentReadContext context,int document,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        MainLoad entry; bool start=false;
        lock(mainSync) {
            if(!mainLoads.TryGetValue((context,document),out entry!)) {
                if(mainLoads.Count>=128) throw new DocumentContentException("Too many main-preview display snapshots.");
                entry=new(); mainLoads.Add((context,document),entry); start=true;
            }
        }
        if(start) { entry.Preparation=LoadMainImageAsync(context,document,entry); entry.Started.TrySetResult(); }
        await entry.Load.WaitAsync(token).ConfigureAwait(false);
        return entry;
    }
    private async Task LoadMainImageAsync(DocumentReadContext context,int document,MainLoad entry)
    {
        using var deadline=new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token,entry.Cancellation.Token);
        var token=lifetime.Token;
        try {
            var image=await catalog.FindMainImageInContextAsync(context,document,0,token).ConfigureAwait(false);
            if (image is not null) image = image with { SourceLifetime = entry.Lifetime };
            var rotations=image is null ? new Dictionary<int,int>() : await catalog.ReadMainImageRotationsAsync(context,image,token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(image is not null && (image.DocumentId!=document || rotations.Any(x=>x.Key<0 || x.Key>=image.DeclaredPages || x.Value is <0 or >3) || rotations.GetValueOrDefault(0)!=image.StoredQuarterTurns)) throw new InvalidDataException("Invalid main display snapshot.");
            lock(mainSync) {
                if(!mainLoads.TryGetValue((context,document),out var current) || !ReferenceEquals(current,entry)) throw new OperationCanceledException(token);
                entry.Completion.TrySetResult(new(image,rotations));
            }
        } catch(OperationCanceledException) { entry.Completion.TrySetCanceled(new CancellationToken(true)); }
        catch(Exception error) { entry.Completion.TrySetException(error); _=entry.Load.Exception; }
    }
    private sealed record MainSnapshot(DocumentImage? Image,IReadOnlyDictionary<int,int> Rotations);
    private sealed class MainLoad
    {
        internal CancellationTokenSource Cancellation {get;}=new();
        internal CancellationToken Lifetime {get;}
        internal MainLoad() { Lifetime=Cancellation.Token; }
        internal TaskCompletionSource Started {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource CancellationIssued {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<MainSnapshot> Completion {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task<MainSnapshot> Load=>Completion.Task;
        internal Task Preparation {get;set;}=Task.CompletedTask;
    }
}
