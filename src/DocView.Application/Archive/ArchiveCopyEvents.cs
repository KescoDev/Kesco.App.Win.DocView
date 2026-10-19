using System.Threading.Channels;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Bounded event rendezvous for explicit archive-copy requests; notifications are hints, never proof of access or completion.</summary>
/// <remarks>The desktop's existing notification consumer publishes document hints. At most sixteen workflows
/// subscribe; each owns one coalescing capacity-one channel and rechecks metadata after every hint. No polling,
/// timers, background tasks or per-event allocations of decoder work. Composition disposes after views drain.</remarks>
public sealed class ArchiveCopyEvents:IDisposable
{
    // Protects subscription registration/removal against notification publication and shutdown.
    private readonly object sync=new();
    private readonly HashSet<ArchiveCopyEventLease> subscriptions=[];
    private bool closed;
    /// <summary>Registers before the request to avoid missing a completion racing its acknowledgement; caller disposes the lease.</summary>
    public ArchiveCopyEventLease Subscribe(DocumentReadContext context,int documentId,int imageId)
    {
        ArgumentNullException.ThrowIfNull(context);ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        lock(sync)
        {
            ObjectDisposedException.ThrowIf(closed,this);if(subscriptions.Count>=16)throw new InvalidOperationException("Archive copy event capacity reached.");
            var lease=new ArchiveCopyEventLease(this,documentId);subscriptions.Add(lease);return lease;
        }
    }
    /// <summary>Coalesces a document hint; zero means reconciliation for every pending request. Metadata still proves exact-image completion.</summary>
    public void Publish(int documentId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(documentId);
        lock(sync){if(closed)return;foreach(var lease in subscriptions)if(documentId==0||lease.DocumentId==documentId)lease.Signal();}
    }
    internal void Release(ArchiveCopyEventLease lease){lock(sync){subscriptions.Remove(lease);lease.Complete();}}
    /// <summary>Completes all pending waits; no event task or resource is abandoned.</summary>
    public void Dispose(){lock(sync){if(closed)return;closed=true;foreach(var lease in subscriptions)lease.Complete();subscriptions.Clear();}}
}

/// <summary>Owned capacity-one completion-hint subscription for a single explicit request.</summary>
/// <remarks>One workflow awaits this channel; producers are the existing notification queue and shutdown.
/// Duplicates/bursts collapse, so the consumer must reread authoritative metadata rather than count events.</remarks>
public sealed class ArchiveCopyEventLease:IDisposable
{
    private readonly ArchiveCopyEvents owner;
    private readonly Channel<bool> hints=Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {SingleReader=true,SingleWriter=false,FullMode=BoundedChannelFullMode.DropOldest});
    private int disposed;
    internal int DocumentId{get;}
    internal ArchiveCopyEventLease(ArchiveCopyEvents owner,int documentId){this.owner=owner;DocumentId=documentId;}
    internal void Signal()=>hints.Writer.TryWrite(true);
    internal void Complete()=>hints.Writer.TryComplete();
    /// <summary>Waits for the next coalesced hint or the workflow's finite cancellation/deadline; the caller owns this task.</summary>
    public async Task WaitAsync(CancellationToken token)
    {await hints.Reader.ReadAsync(token).ConfigureAwait(false);}
    /// <summary>Unregisters once and releases the pending channel.</summary>
    public void Dispose(){if(Interlocked.Exchange(ref disposed,1)==0)owner.Release(this);}
}
