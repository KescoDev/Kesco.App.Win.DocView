using System.Threading.Channels;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable MVC owner of local display state and one bounded, coalescing asynchronous save queue.</summary>
/// <remarks>The View owns/awaits Initialize and Dispose, calls updates on its UI context, and never performs file I/O.
/// Latest immutable snapshots replace intermediate layout events. One consumer owns saves; exceptions are logged
/// by type without profile contents. Shutdown completes the queue and drains the last snapshot with a deadline.
/// No timers, unbounded fire-and-forget work or synchronous UI waits.</remarks>
public sealed class WorkspaceDisplayController(IWorkspaceDisplayStore? store,ILogger logger) : IAsyncDisposable
{
    private readonly Channel<WorkspaceDisplayPreferences> queue=Channel.CreateBounded<WorkspaceDisplayPreferences>(
        new BoundedChannelOptions(1){SingleReader=true,SingleWriter=true,FullMode=BoundedChannelFullMode.DropOldest});
    private readonly CancellationTokenSource lifetime=new();
    private Task? consumer;
    private bool closed;
    private readonly Dictionary<DocumentListStyle,DocumentListProfile> defaults=[];
    /// <summary>Current validated immutable local snapshot, independent of catalog DB settings.</summary>
    public WorkspaceDisplayPreferences Current {get;private set;}=WorkspaceDisplayPreferences.Default;
    /// <summary>Loads once before initial navigation; invalid/unavailable preferences preserve defaults and emit a warning.</summary>
    public async Task InitializeAsync(CancellationToken token=default)
    {
        if(closed||consumer is not null)return;
        if(store is not null)
            try{var value=await store.ReadAsync(token);value.Validate();if(!closed)Current=value;}
            catch(Exception error)when(error is not OperationCanceledException){logger.LogWarning("Display preferences unavailable ({ErrorType}); defaults retained",error.GetType().Name);}
        if(!closed)consumer=ConsumeAsync();
    }
    /// <summary>Returns the saved source style or a detached default profile.</summary>
    public DocumentListProfile Profile(DocumentListStyle style)
    {
        var saved=Current.Profiles.FirstOrDefault(x=>x.Style==style);if(saved is not null)return saved;
        if(!defaults.TryGetValue(style,out var value)){value=WorkspaceDisplayPreferences.DefaultProfile(style);defaults.Add(style,value);}return value;
    }
    /// <summary>Copies a confirmed column/sort profile and enqueues the latest complete snapshot.</summary>
    public void SetProfile(DocumentListProfile profile)=>Update(Current with
    {Profiles=Array.AsReadOnly(Current.Profiles.Where(x=>x.Style!=profile.Style).Append(profile with{Columns=Array.AsReadOnly(profile.Columns.ToArray())}).ToArray())});
    /// <summary>Updates explicit message/splitter layout, preserving independent list styles.</summary>
    public void SetLayout(WorkspaceLayoutPreference layout)=>Update(Current with{Layout=layout});
    private void Update(WorkspaceDisplayPreferences value)
    {
        if(closed)return;value.Validate();Current=value;
        if(store is not null&&!queue.Writer.TryWrite(value))throw new InvalidOperationException("Display queue closed.");
    }
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach(var value in queue.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                if(store is null)continue;
                try{await store.WriteAsync(value,lifetime.Token).ConfigureAwait(false);}
                catch(OperationCanceledException)when(lifetime.IsCancellationRequested){break;}
                catch(Exception error){logger.LogWarning("Display preferences save failed ({ErrorType})",error.GetType().Name);}
            }
        }
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){ }
    }
    /// <summary>Observes the last save; shutdown deadline cancels cooperative file I/O without leaving a detached worker.</summary>
    public async ValueTask DisposeAsync()
    {
        if(closed)return;closed=true;queue.Writer.TryComplete();lifetime.CancelAfter(TimeSpan.FromSeconds(6));
        if(consumer is not null)await consumer.ConfigureAwait(false);lifetime.Dispose();
    }
}
