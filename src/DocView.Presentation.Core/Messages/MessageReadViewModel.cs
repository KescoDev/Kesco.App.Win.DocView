using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>MVVM owner of manual and automatic message marks, shared-history registration and post-write reconciliation.</summary>
/// <remarks>UI-context entry points. A capacity-one write queue serializes actions; repeats while busy share the accepted task.
/// A separate latest-selection queue owns at most one cancellable deadline wait and one pending selection.
/// This wait implements legacy ReadTimeout, never periodic polling. Each task/resource has an owning consumer;
/// shutdown cancels waiting/I/O and drains both queues. Confirmed writes enter history before later cancellable work.</remarks>
public sealed partial class MessageReadViewModel(MessageReadService service, WorkHistoryViewModel history,
    Func<Task> reconcile, TimeProvider? timeProvider = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Channel<WriteJob> writes = Channel.CreateBounded<WriteJob>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true });
    private readonly Channel<AutoJob> selections = Channel.CreateBounded<AutoJob>(new BoundedChannelOptions(1) { SingleReader = false, SingleWriter = true });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? waiting;
    private CancellationTokenSource? writeCancellation;
    private Task? writeConsumer, autoConsumer, initialization, disposal;
    private Task active = Task.CompletedTask;
    private long selectionRevision;
    private bool disposed, suspended;
    private MessageReadOptions? options;
    /// <summary>One accepted write (and its reconciliation) owns this controller; the window disables conflicting editors/history.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Unknown write outcome blocks another mark until an explicit archive refresh.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Safe write/configuration outcome; includes confirmed partial progress after cancellation/failure.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Observed only on the owning presentation context.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Loads existing delay settings once; failure disables automatic marking while manual commands remain available.</summary>
    public Task InitializeAsync() => initialization ??= InitializeCoreAsync();
    /// <summary>Owns settings loading for this window lifetime; no fallback writes or hidden default on provider failure.</summary>
    private async Task InitializeCoreAsync()
    {
        long revision = optionsRevision;
        try { var loaded = await service.LoadOptionsAsync(lifetime.Token); if (!disposed && revision == optionsRevision) options = loaded; }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { Status = "Не удалось загрузить настройку автопрочтения. Доступна ручная отметка."; Changed(); }
    }
    /// <summary>Arms one real-time deadline after an authorized single-document selection; changing selection cancels obsolete waiting.</summary>
    public void ArmAutomatic(int documentId, bool unread)
    {
        CancelAutomatic();
        if (disposed || suspended || IsBusy || RequiresRefresh || !unread || options is not { DelayMilliseconds: > 0 }) return;
        selections.Writer.TryWrite(new(selectionRevision, documentId, (timeProvider ?? TimeProvider.System).GetUtcNow().AddMilliseconds(options.DelayMilliseconds)));
        autoConsumer ??= ConsumeAutomaticAsync();
    }
    /// <summary>Invalidates pending automatic work without cancelling a write already accepted into the mutation queue.</summary>
    public void CancelAutomatic()
    {
        selectionRevision++; waiting?.Cancel();
        while (selections.Reader.TryRead(out _)) { }
    }
    /// <summary>Explicit user cancellation stops waiting and current I/O; previously committed tuples remain in history.</summary>
    public void Cancel() { CancelAutomatic(); writeCancellation?.Cancel(); }
    /// <summary>The owning window suspends automatic entry during editors/history; it does not rearm unchanged documents on resume.</summary>
    public void SetSuspended(bool value)
    { if (suspended == value) return; suspended = value; if (value) CancelAutomatic(); }
    /// <summary>Explicit successful archive refresh resolves the UI's uncertain-write gate; it never retries the previous operation.</summary>
    public void Reconciled() { RequiresRefresh = false; Changed(); }
    /// <summary>Captures selected IDs and direction; Space calls with readOnly=true and never creates an unread mark.</summary>
    public Task MarkAsync(IReadOnlyList<WorkDocument> documents, bool readOnly = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active;
        bool read = documents.Any(d => !d.IsRead);
        if (documents.Count == 0 || RequiresRefresh || suspended || (readOnly && !read)) return Task.CompletedTask;
        return Enqueue(documents.Select(d => d.DocumentId).Distinct().ToArray(), read);
    }
    /// <summary>Original pre-compose database mark using captured IDs without fabricated Work rows.</summary>
    public Task MarkCapturedIdsAsync(IReadOnlyList<int> documents)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active;
        int[] ids = documents.ToArray();
        if (ids.Length is 0 or > 100 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length) throw new ArgumentException("Invalid message document selection.");
        return RequiresRefresh || suspended ? Task.CompletedTask : Enqueue(ids, true);
    }
    /// <summary>Owner cancels the one accepted mark before joining a pre-compose command during shutdown.</summary>
    public void CancelPendingWrites() { if (!disposed) writeCancellation?.Cancel(); }
    /// <summary>Accepts one captured mutation and creates its cancellable resource; the consumer owns disposal/completion.</summary>
    private Task Enqueue(int[] ids, bool read)
    {
        CancelAutomatic(); IsBusy = true;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        writeCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        if (!writes.Writer.TryWrite(new(ids, read, completion, writeCancellation))) throw new InvalidOperationException("Message mutation queue invariant violated.");
        writeConsumer ??= ConsumeWritesAsync(); Changed(); return active;
    }
    /// <summary>Serially observes committed tuples and always attempts a read-only reconciliation after an attempted write.</summary>
    private async Task ConsumeWritesAsync()
    {
        await foreach (var job in writes.Reader.ReadAllAsync())
        {
            int completed = 0;
            try
            {
                await foreach (var receipt in service.MarkSelectionAsync(job.Ids, job.Read, job.Cancellation.Token))
                { history.RecordRead(receipt); completed++; }
                Status = $"{(job.Read ? "Прочитано" : "Непрочитано")}. Обработано: {completed}.";
            }
            catch (MessageReadBatchException error)
            { RequiresRefresh = true; Status = $"Подтверждено: {completed}; не подтверждено: {error.FailedTuples}. Обновите архив перед новой отметкой."; }
            catch (Exception)
            { RequiresRefresh = true; Status = $"Подтверждено: {completed}. Остальной результат не подтверждён. Обновите архив перед новой отметкой."; }
            finally
            {
                try { if (!disposed) await reconcile(); }
                catch (Exception) { RequiresRefresh = true; Status = "Отметка выполнена или частично выполнена; обновление архива не удалось. Нажмите F5."; }
                writeCancellation = null; job.Cancellation.Dispose(); IsBusy = false; Changed(); job.Completion.TrySetResult();
            }
        }
    }
    /// <summary>Owns one deadline wait; producers cancel it on selection changes. Only the still-current selection can enqueue a write.</summary>
    private async Task ConsumeAutomaticAsync()
    {
        await foreach (var job in selections.Reader.ReadAllAsync())
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            waiting = cancellation;
            try
            {
                var clock = timeProvider ?? TimeProvider.System; var delay = job.Due - clock.GetUtcNow();
                if (delay > TimeSpan.Zero) await Task.Delay(delay, clock, cancellation.Token);
                waiting = null;
                if (job.Revision == selectionRevision && !disposed && !suspended && !IsBusy && !RequiresRefresh)
                    await Enqueue([job.Document], true);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            finally { waiting = null; }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Cancels and drains auto/mark consumers before the shared history, model and logging are disposed.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        disposed = true; CancelAutomatic(); lifetime.Cancel(); selections.Writer.TryComplete(); writes.Writer.TryComplete();
        if (initialization is not null) await initialization;
        if (autoConsumer is not null) await autoConsumer;
        if (writeConsumer is not null) await writeConsumer;
        lifetime.Dispose();
    }
    private sealed record WriteJob(int[] Ids, bool Read, TaskCompletionSource Completion, CancellationTokenSource Cancellation);
    private sealed record AutoJob(long Revision, int Document, DateTimeOffset Due);
}

