using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Один ограниченный читатель выбора; страницы, фокус и повторный одинаковый выбор не вызывают SQL.</summary>
public sealed class TypedFormMenuAdmission60 : IAsyncDisposable
{
    private readonly TypedElectronicFormService60 service;
    private readonly Func<Action, Task> dispatch;
    private readonly Channel<(DocumentReadContext Context, int Id, long Revision)> changes = Channel.CreateBounded<(DocumentReadContext, int, long)>(
        new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? active;
    private readonly Task consumer;
    private DocumentReadContext? context;
    private int? id;
    private long revision;
    private bool closed;
    private readonly object sync = new();
    public TypedElectronicFormMenu60? Snapshot { get; private set; }
    public event Action<Exception>? Failed;
    public TypedFormMenuAdmission60(TypedElectronicFormService60 service, Func<Action, Task> dispatch)
    { this.service = service; this.dispatch = dispatch; consumer = ConsumeAsync(); }
    public void Select(DocumentReadContext? origin, int? documentId)
    {
        lock (sync)
        {
        if (closed || context == origin && id == documentId) return;
        context = origin; id = documentId; revision++; Snapshot = null; active?.Cancel();
        if (origin is not null && documentId is > 0) changes.Writer.TryWrite((origin, documentId.Value, revision));
        }
    }
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var intent in changes.Reader.ReadAllAsync(lifetime.Token))
            {
                using var read = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                lock (sync) { if (intent.Revision != revision || closed) continue; active = read; }
                try
                {
                    var result = await service.ReadAsync(intent.Context, intent.Id, read.Token);
                    if (result is not null && result.DocumentId != intent.Id) throw new InvalidDataException("Wrong form-menu document identity.");
                    await dispatch(() => { lock (sync) { if (!closed && intent.Revision == revision) Snapshot = result; } });
                }
                catch (OperationCanceledException) when (read.IsCancellationRequested) { }
                catch (Exception error) { await dispatch(() => { lock (sync) { if (!closed && intent.Revision == revision) Failed?.Invoke(error); } }); }
                finally { lock (sync) active = null; }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    public async ValueTask DisposeAsync()
    {
        bool owns;
        lock (sync)
        {
            owns = !closed;
            if (owns) { closed = true; revision++; lifetime.Cancel(); active?.Cancel(); changes.Writer.TryComplete(); }
        }
        await consumer;
        if (owns) { lifetime.Dispose(); Snapshot = null; }
    }
}
