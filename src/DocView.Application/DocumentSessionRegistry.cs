using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Shared content-session identity includes the captured origin; document ID alone never merges different authorities.</summary>
public sealed record DocumentSessionKey(DocumentReadContext Context,int DocumentId);

/// <summary>Window lease borrowing one session's content services; the caller owns and asynchronously releases it.</summary>
/// <remarks>Viewport state belongs to each presentation controller, not this shared lease. Lifetime cancels on owner release
/// or registry shutdown. Services/renderer must never be disposed directly by a single window.</remarks>
public sealed class DocumentViewLease:IAsyncDisposable
{
    private readonly DocumentSessionRegistry registry;
    private readonly CancellationTokenSource lifetime;
    private int released;
    /// <summary>Captured authorized origin and document identity, independent of WPF.</summary>
    public DocumentSessionKey Key {get;}
    /// <summary>Borrowed exact-image catalog shared by the session's consumers.</summary>
    public DocumentContentCatalog Content {get;}
    /// <summary>Cancellation propagated by the View to its session requests.</summary>
    public CancellationToken Lifetime=>lifetime.Token;
    internal DocumentViewLease(DocumentSessionRegistry registry,DocumentSessionKey key,DocumentContentCatalog content,CancellationToken token)
    {this.registry=registry;Key=key;Content=content;lifetime=CancellationTokenSource.CreateLinkedTokenSource(token);}
    /// <summary>Cancels this View and releases one consumer; the last release drains its session renderer.</summary>
    public async ValueTask DisposeAsync()
    {if(Interlocked.Exchange(ref released,1)!=0)return;await lifetime.CancelAsync().ConfigureAwait(false);
        try{await registry.ReleaseAsync(this).ConfigureAwait(false);}finally{lifetime.Dispose();}}
}

/// <summary>Owns bounded multiwindow document resources and the global active-decoder budget.</summary>
/// <remarks>Composition owns the registry. Acquire creates one session per exact origin/document and one consumer lease
/// per window. Last release disposes the renderer, never another window's viewport. Maximum eight live sessions,
/// sixteen leases per session and two active decodes by default. Factory must allocate a lazy owned adapter;
/// it must not synchronously open files or start a blocking native UI/runtime on the caller thread.
/// Registry operations are asynchronous on any context, no Dispatcher/timer and no fire-and-forget tasks.
/// Shutdown cancels all leases and drains every renderer; callers first close their presentation controllers.</remarks>
public sealed class DocumentSessionRegistry: IAsyncDisposable
{
    private readonly IDocumentContentReader reader;
    private readonly IArchiveLocationProvider locations;
    private readonly Func<IImagePageRenderer> factory;
    private readonly ILogger<DocumentContentCatalog> logger;
    // Serializes session/consumer registration and last-owner removal, including the awaited renderer drain.
    private readonly SemaphoreSlim gate=new(1,1);
    // Protects the maximum number of simultaneously allocating native decoder frames across all sessions.
    private readonly SemaphoreSlim decoders;
    private readonly CancellationTokenSource lifetime=new();
    private readonly Dictionary<DocumentSessionKey,Session> sessions=[];
    private readonly int maximumSessions,maximumLeases;
    private bool closed;
    // Ensures concurrent shutdown callers await the same complete cleanup, not just the closed flag.
    private readonly object shutdownSync=new();
    private Task? shutdown;
    /// <summary>Creates a registry with explicit resource budgets and borrowed metadata/location adapters.</summary>
    public DocumentSessionRegistry(IDocumentContentReader reader,IArchiveLocationProvider locations,Func<IImagePageRenderer> factory,
        ILogger<DocumentContentCatalog> logger,int maximumSessions=8,int maximumLeases=16,int maximumActiveDecoders=2)
    {
        if(maximumSessions is <1 or >32||maximumLeases is <1 or >32||maximumActiveDecoders is <1 or >4)
            throw new ArgumentOutOfRangeException(nameof(maximumSessions));
        this.reader=reader;this.locations=locations;this.factory=factory;this.logger=logger;
        this.maximumSessions=maximumSessions;this.maximumLeases=maximumLeases;decoders=new(maximumActiveDecoders,maximumActiveDecoders);
    }

    /// <summary>Acquires an owned view lease without loading metadata, pages, browser content or file bytes.</summary>
    public async Task<DocumentViewLease> AcquireAsync(DocumentSessionKey key,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(key.Context);if(key.DocumentId<=0)throw new ArgumentOutOfRangeException(nameof(key));
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(closed,this);token.ThrowIfCancellationRequested();
            if(!sessions.TryGetValue(key,out var session))
            {
                if(sessions.Count>=maximumSessions)throw new DocumentContentException("Закройте одно из открытых окон документов.");
                var renderer=new BoundedRenderer(factory(),decoders,lifetime.Token);
                session=new(new DocumentContentCatalog(reader,locations,renderer,logger),renderer);sessions.Add(key,session);
            }
            if(session.Leases.Count>=maximumLeases)throw new DocumentContentException("Достигнут предел окон одного документа.");
            var lease=new DocumentViewLease(this,key,session.Content,lifetime.Token);session.Leases.Add(lease);return lease;
        }
        finally{gate.Release();}
    }

    internal async ValueTask ReleaseAsync(DocumentViewLease lease)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if(!sessions.TryGetValue(lease.Key,out var session)||!session.Leases.Remove(lease))return;
            if(session.Leases.Count!=0)return;
            sessions.Remove(lease.Key);await session.Renderer.DisposeAsync().ConfigureAwait(false);
        }
        finally{gate.Release();}
    }

    /// <summary>Refuses new leases, cancels all consumers and observes renderer cleanup; repeat disposal is harmless.</summary>
    public ValueTask DisposeAsync(){lock(shutdownSync)return new(shutdown??=ShutdownAsync());}
    private async Task ShutdownAsync()
    {
        Session[] owned;
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            closed=true;owned=sessions.Values.ToArray();sessions.Clear();
        }
        finally{gate.Release();}
        // Cancellation callbacks may release a lease; never await them while holding session registration.
        var failures=new List<Exception>();
        try{await lifetime.CancelAsync().ConfigureAwait(false);}catch(Exception error){failures.Add(error);}
        foreach(var session in owned)
            try{await session.Renderer.DisposeAsync().ConfigureAwait(false);}catch(Exception error){failures.Add(error);}
        if(failures.Count>0)throw new AggregateException("Document session cleanup failed.",failures);
    }

    private sealed class Session(DocumentContentCatalog content,IImagePageRenderer renderer)
    {internal DocumentContentCatalog Content{get;}=content;internal IImagePageRenderer Renderer{get;}=renderer;
        internal HashSet<DocumentViewLease> Leases{get;}=[];}

    /// <summary>Owns one renderer while borrowing the registry-wide allocation budget and lifetime token.</summary>
    private sealed class BoundedRenderer(IImagePageRenderer inner,SemaphoreSlim capacity,CancellationToken lifetime):IImagePageRenderer
    {
        public async Task<PageFrame> RenderAsync(DocumentImage image,int pageIndex,int maxWidth,int maxHeight,int quarterTurns,CancellationToken token)
        {
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime);
            await capacity.WaitAsync(linked.Token).ConfigureAwait(false);
            try{return await inner.RenderAsync(image,pageIndex,maxWidth,maxHeight,quarterTurns,linked.Token).ConfigureAwait(false);}
            finally{capacity.Release();}
        }
        public ValueTask DisposeAsync()=>inner.DisposeAsync();
    }
}
