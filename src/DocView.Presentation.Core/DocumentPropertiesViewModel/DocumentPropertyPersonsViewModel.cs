using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Lazy property-person viewport: one active plus one coalesced pending read, with no unbounded name cache.</summary>
/// <remarks>Property editor produces captured immutable input/page intents on its presentation context. One consumer owns
/// cancellation/errors/completion; new input cancels and replaces old reads, never publishes a stale date/name result.
/// At most 100 display rows are retained. No timer/WPF/provider types or automatic directory writes. Owner drains this
/// child before closing the property window; pending callers always observe completion even when superseded.</remarks>
public sealed class DocumentPropertyPersonsViewModel(DocumentPropertyPersonsService service, DocumentReadContext context,
    int documentId, ILogger logger) : INotifyPropertyChanged, IAsyncDisposable
{
    private sealed record Request(long Generation, DocumentPropertySnapshot Original, DocumentPropertyDraft Draft,
        PageRequest Page, TaskCompletionSource Completion);
    private readonly Channel<Request> queue = Channel.CreateBounded<Request>(new BoundedChannelOptions(1)
    { SingleReader = false, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? active;
    private Task? consumer, disposal;
    private long generation;
    private bool closed;
    /// <summary>Only the current visible person viewport; input changes invalidate it before any new read.</summary>
    public DocumentPropertyPersonPage? Page { get; private set; }
    /// <summary>Current visible page offset, for explicit next/previous navigation.</summary>
    public int Offset { get; private set; }
    /// <summary>One read is active or pending; separate from property-write busy state.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Safe loading/empty/error/revocation text; personal captions never become diagnostic text.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Called only when the person section is visible; superseded calls complete without issuing another directory write.</summary>
    public Task ShowAsync(DocumentPropertySnapshot original, DocumentPropertyDraft draft, PageRequest page)
    {
        if (closed) return Task.CompletedTask;
        if (original.DocumentId != documentId || page.Size > 100) throw new ArgumentException("Invalid person viewport scope.");
        active?.Cancel(); long version = ++generation;
        if (queue.Reader.TryRead(out var superseded)) superseded.Completion.TrySetResult();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.Writer.TryWrite(new(version, original, draft, page, completion))) throw new InvalidOperationException("Person viewport queue invariant.");
        Page = null; IsBusy = true; Status = "Загрузка лиц…"; Offset = page.Offset;
        consumer ??= ConsumeAsync(); Changed(); return completion.Task;
    }

    /// <summary>Draft/date/revocation changes clear labels and cancel pending reads; no invisible section starts I/O automatically.</summary>
    public void Invalidate()
    {
        if (closed) return;
        ++generation; active?.Cancel();
        if (queue.Reader.TryRead(out var pending)) pending.Completion.TrySetResult();
        Page = null; IsBusy = false; Status = ""; Changed();
    }
    private async Task ConsumeAsync()
    {
        await foreach (var request in queue.Reader.ReadAllAsync())
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); active = cancellation;
            try
            {
                if (closed || request.Generation != generation) continue;
                var page = await service.ReadAsync(context, request.Original, request.Draft, request.Page, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (!closed && request.Generation == generation)
                { Page = page; Status = page is null ? "Документ или права недоступны." : page.Items.IsEmpty ? "Лица не выбраны." : ""; }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                logger.LogWarning("Property person viewport failed: {ExceptionType}", error.GetType().Name);
                if (!closed && request.Generation == generation) Status = "Не удалось загрузить лица. Повторите загрузку.";
            }
            finally
            {
                active = null;
                if (request.Generation == generation) IsBusy = false;
                request.Completion.TrySetResult(); Changed();
            }
        }
    }
    private void Changed()
    {
        if (closed) return;
        try { PropertyChanged?.Invoke(this, new(null)); }
        catch (Exception error) { try { logger.LogWarning(error, "Property person view notification failed"); } catch { /* Preserve queue ownership even if diagnostics also fails. */ } }
    }
    /// <summary>Rejects new producers, cancels I/O, completes pending callers and joins the single consumer.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    { closed = true; ++generation; lifetime.Cancel(); active?.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); PropertyChanged = null; }
}
