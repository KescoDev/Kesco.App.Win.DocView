using System.Threading.Channels;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Ограниченно ожидает события явных запросов архивного копирования; уведомления служат подсказками, а не доказательством доступа или завершения.</summary>
/// <remarks>The desktop's existing notification consumer publishes document hints. At most sixteen workflows
/// subscribe; each owns one coalescing capacity-one channel and rechecks metadata after every hint. No polling,
/// timers, background tasks or per-event allocations of decoder work. Composition disposes after views drain.</remarks>
public sealed class ArchiveCopyEvents:IDisposable
{
    // Protects subscription registration/removal against notification publication and shutdown.
    private readonly object sync=new();
    private readonly HashSet<ArchiveCopyEventLease> subscriptions=[];
    private bool closed;
    /// <summary>Регистрируется до запроса, чтобы не пропустить завершение одновременно с подтверждением приёма; вызывающая сторона освобождает регистрацию.</summary>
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
    /// <summary>Объединяет уведомления документа; ноль требует сверки всех ожидающих запросов. Завершение для точного изображения подтверждается метаданными.</summary>
    public void Publish(int documentId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(documentId);
        lock(sync){if(closed)return;foreach(var lease in subscriptions)if(documentId==0||lease.DocumentId==documentId)lease.Signal();}
    }
    internal void Release(ArchiveCopyEventLease lease){lock(sync){subscriptions.Remove(lease);lease.Complete();}}
    /// <summary>Завершает все ожидания, не оставляя бесхозных задач и ресурсов.</summary>
    public void Dispose(){lock(sync){if(closed)return;closed=true;foreach(var lease in subscriptions)lease.Complete();subscriptions.Clear();}}
}

/// <summary>Владеет подпиской с очередью на одно уведомление о завершении единственного явного запроса.</summary>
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
    /// <summary>Ожидает следующее объединённое уведомление, отмену или истечение срока операции; задача принадлежит вызывающей стороне.</summary>
    public async Task WaitAsync(CancellationToken token)
    {await hints.Reader.ReadAsync(token).ConfigureAwait(false);}
    /// <summary>Однократно снимает регистрацию и освобождает ожидающий канал.</summary>
    public void Dispose(){if(Interlocked.Exchange(ref disposed,1)==0)owner.Release(this);}
}
