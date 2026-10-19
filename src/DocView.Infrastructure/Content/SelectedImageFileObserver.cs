using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Событийные уведомления об устаревании локальных архивных файлов одного выбранного представления; направляет их в существующую очередь уведомлений.</summary>
/// <remarks>Composition/View owns this observer. A capacity-one selection queue coalesces replacements; one owned consumer
/// reads authorized copy metadata and registers at most sixteen local fixed-drive watchers off the Dispatcher.
/// No remote watcher, periodic timer, file byte read or replication is performed. Every hint is only invalidation,
/// never authorization; downstream refresh rechecks database/file state. Shutdown cancels lookup and disposes all watchers.</remarks>
public sealed class SelectedImageFileObserver:IAsyncDisposable
{
    private readonly IArchiveLocationProvider locations;
    private readonly Action<DatabaseNotification> publish;
    private readonly ILogger logger;
    private readonly Channel<bool> changes=Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {SingleReader=true,SingleWriter=false,FullMode=BoundedChannelFullMode.DropOldest});
    private readonly CancellationTokenSource lifetime=new();
    private readonly Task consumer;
    // Protects captured selection generation and cancellation publication; watchers belong solely to the consumer.
    private readonly object sync=new();
    private Selection? wanted;
    private CancellationTokenSource? request;
    private long generation;
    private bool closed;
    private Task? disposal;

    /// <summary>Создаёт бездействующего наблюдателя; отправитель предоставляет фактический текущий выбор, а не пути интерфейса.</summary>
    public SelectedImageFileObserver(IArchiveLocationProvider locations,Action<DatabaseNotification> publish,ILogger logger)
    {this.locations=locations;this.publish=publish;this.logger=logger;consumer=ConsumeAsync();}

    /// <summary>Обновляет текущие неизменные область и изображение и отменяет устаревший поиск без отдельной Task на событие.</summary>
    public void Select(DocumentReadContext? context,DocumentImageMetadata? image)
    {
        CancellationTokenSource? cancel;
        lock(sync)
        {
            if(closed)return;
            if(wanted?.Context==context&&wanted?.Image==image)return;
            wanted=context is null||image is null?null:new(context,image,++generation);
            if(wanted is null)generation++;
            cancel=request;
        }
        CancelLookup(cancel);changes.Writer.TryWrite(true);
    }

    /// <summary>Последовательный владелец поиска и наблюдателя; обработчики FileSystemWatcher только ставят уведомления текущего документа в очередь.</summary>
    private async Task ConsumeAsync()
    {
        var watchers=new List<FileSystemWatcher>();
        try
        {
            await foreach(bool _ in changes.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                foreach(var watcher in watchers)watcher.Dispose();watchers.Clear();
                Selection? selection;CancellationTokenSource? previous;
                var tokenSource=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                tokenSource.CancelAfter(TimeSpan.FromSeconds(10));
                lock(sync){selection=wanted;previous=request;request=tokenSource;}
                previous?.Dispose();
                if(selection is null)continue;
                try
                {
                    var copies=await locations.ReadAsync(selection.Context,selection.Image.DocumentId,selection.Image.ImageId,tokenSource.Token).ConfigureAwait(false);
                    tokenSource.Token.ThrowIfCancellationRequested();
                    if(copies is null){Hint(selection);continue;}
                    if(copies.Count>16)throw new InvalidDataException("Too many watched copies.");
                    foreach(var copy in copies.Where(x=>x.IsLocal).DistinctBy(x=>x.Root,StringComparer.OrdinalIgnoreCase))
                    {
                        tokenSource.Token.ThrowIfCancellationRequested();
                        if(!Path.IsPathFullyQualified(copy.Root))continue;
                        string root=Path.GetFullPath(copy.Root);
                        if(root.StartsWith("\\\\",StringComparison.Ordinal)||
                            new DriveInfo(Path.GetPathRoot(root)!).DriveType!=DriveType.Fixed)continue;
                        string file=ArchiveImagePath.Resolve(root,selection.Image.ImageId,selection.Image.Format);
                        string directory=Path.GetDirectoryName(file)!;bool parent=!Directory.Exists(directory);
                        if(parent){directory=root;if(!Directory.Exists(directory))continue;}
                        string filter=parent?Path.GetFileName(Path.GetDirectoryName(file))??throw new InvalidDataException("Missing image directory."):Path.GetFileName(file);
                        var watcher=new FileSystemWatcher(directory,filter)
                        {IncludeSubdirectories=false,NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.FileName|NotifyFilters.DirectoryName,
                            InternalBufferSize=4096};
                        watcher.Changed+=(_,_)=>Hint(selection);watcher.Created+=(_,_)=>{Hint(selection);if(parent)changes.Writer.TryWrite(true);};
                        watcher.Deleted+=(_,_)=>Hint(selection);watcher.Renamed+=(_,_)=>Hint(selection);
                        watcher.Error+=(_,_)=>{Hint(selection);changes.Writer.TryWrite(true);};
                        watchers.Add(watcher);watcher.EnableRaisingEvents=true;
                    }
                    logger.LogDebug("Archive file watchers bound: document {DocumentId}, image {ImageId}, count {Count}",
                        selection.Image.DocumentId,selection.Image.ImageId,watchers.Count);
                }
                catch(OperationCanceledException)when(tokenSource.IsCancellationRequested){}
                catch(Exception error){logger.LogWarning("Archive file observation unavailable: {ExceptionType}",error.GetType().Name);Hint(selection);}
            }
        }
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        finally{foreach(var watcher in watchers)watcher.Dispose();lock(sync){request?.Dispose();request=null;}}
    }
    private void Hint(Selection selection)
    {
        lock(sync){if(closed||wanted?.Generation!=selection.Generation)return;}
        publish(new(DatabaseNotificationKind.Document,DocumentId:selection.Image.DocumentId));
    }
    /// <summary>Выбор может сменить поиск одновременно с освобождением прежнего источника отмены его единственным обработчиком.</summary>
    private static void CancelLookup(CancellationTokenSource? source)
    {try{source?.Cancel();}catch(ObjectDisposedException){/* The consumer already completed this obsolete lookup. */}}
    /// <summary>Останавливает отправителей и дожидается освобождения метаданных и наблюдателя; наблюдатель не переживает представление документа.</summary>
    public ValueTask DisposeAsync(){lock(sync){closed=true;return new(disposal??=Task.Run(DisposeCoreAsync));}}
    private async Task DisposeCoreAsync(){await lifetime.CancelAsync().ConfigureAwait(false);changes.Writer.TryComplete();await consumer.ConfigureAwait(false);}
    private sealed record Selection(DocumentReadContext Context,DocumentImageMetadata Image,long Generation);
}
