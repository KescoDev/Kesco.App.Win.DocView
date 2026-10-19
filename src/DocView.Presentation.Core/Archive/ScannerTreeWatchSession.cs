using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Один рекурсивный наблюдатель метаданных с объединёнными уведомлениями о недействительности каталогов и ожидаемым завершением владельца.</summary>
public sealed class ScannerTreeWatchSession : IAsyncDisposable
{
    private readonly IIncomingFileSource source;
    private readonly string root;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<string> paths = Channel.CreateBounded<string>(256);
    private readonly Task watch;
    private Task consumer = Task.CompletedTask;
    private int overflow, started;
    public ScannerTreeWatchSession(string root, IIncomingFileSource source)
    { this.root = Path.GetFullPath(root); this.source = source; watch = WatchAsync(); }
    public void Start(Func<string,CancellationToken,Task> refresh)
    {
        if (Interlocked.Exchange(ref started,1)!=0) throw new InvalidOperationException("Scanner watcher already started.");
        consumer = ConsumeAsync(refresh);
    }
    private async Task WatchAsync()
    {
        try
        {
            await foreach(var change in source.ChangesAsync(lifetime.Token).ConfigureAwait(false))
            {
                string parent = root;
                if(change.Kind != IncomingChangeKind.RescanRequired && change.RelativeName is { } name)
                {
                    string full = Path.GetFullPath(Path.Combine(root,name));
                    if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) continue;
                    parent = Path.GetDirectoryName(full)!;
                }
                if (!paths.Writer.TryWrite(parent)) Interlocked.Exchange(ref overflow,1);
            }
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested) { }
        catch { Interlocked.Exchange(ref overflow,1); paths.Writer.TryWrite(root); }
        finally { paths.Writer.TryComplete(); }
    }
    private async Task ConsumeAsync(Func<string,CancellationToken,Task> refresh)
    {
        try
        {
            while(await paths.Reader.WaitToReadAsync(lifetime.Token).ConfigureAwait(false))
            {
                await Task.Delay(80,lifetime.Token).ConfigureAwait(false);
                var batch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while(paths.Reader.TryRead(out var path)) batch.Add(path);
                if(Interlocked.Exchange(ref overflow,0)!=0) { batch.Clear(); batch.Add(root); }
                foreach(var path in batch.OrderBy(x=>x.Length))
                {
                    if(batch.Any(parent=>parent.Length<path.Length && path.StartsWith(parent.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))) continue;
                    await refresh(path,lifetime.Token).ConfigureAwait(false);
                }
            }
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested) { }
    }
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        try { await Task.WhenAll(watch,consumer).ConfigureAwait(false); }
        finally { await source.DisposeAsync().ConfigureAwait(false); lifetime.Dispose(); }
    }
}
