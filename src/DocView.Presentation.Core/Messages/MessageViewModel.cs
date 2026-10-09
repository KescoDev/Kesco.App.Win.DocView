using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>MVVM controller for the passive message panel; selection is captured after the archive validates a metadata card.</summary>
/// <remarks>All entry points and notifications belong to the owning presentation context. One consumer starts lazily there.
/// The bounded channel holds only the latest pending read; producers drop/complete superseded jobs and cancel the active read.
/// No polling or retry. Every returned task completes, including dropped jobs; Dispose cancels and drains the consumer.
/// Providers may ignore cancellation, but revision checks prevent stale results and concurrency remains one.</remarks>
public sealed partial class MessageViewModel(MessageBrowser browser, Func<int>? getUtcOffsetHours = null) : INotifyPropertyChanged, IAsyncDisposable
{
    // Existing message adapters use the current local whole-hour display offset, not historical DST conversion.
    private readonly Func<int> utcOffsetHours = getUtcOffsetHours ?? (() => TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).Hours);
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1)
    { SingleReader = false, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private Task? consumer, disposal;
    private Job? active;
    private DocumentReadContext? folder;
    private int documentId;
    private long revision;
    private bool disposed;
    /// <summary>Visible bounded page only; cleared as soon as its selection or page becomes obsolete.</summary>
    public IReadOnlyList<DocumentMessage> Items { get; private set; } = [];
    /// <summary>Hidden panels retain selection identity but do not issue reads.</summary>
    public bool IsVisible { get; private set; } = true;
    /// <summary>A captured document identity is bound; this presentation fact never proves current authorization.</summary>
    public bool HasContext => folder is not null && documentId > 0;
    /// <summary>The latest requested page has not completed yet.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Start of the requested page in server order.</summary>
    public int Offset { get; private set; }
    /// <summary>Enables forward navigation after a look-ahead row was observed.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Safe empty/loading/error/availability state; never exposes provider messages.</summary>
    public string Status { get; private set; } = "Выберите один документ.";
    /// <summary>Observed by the passive WPF view on its own context.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Captures authorized context; owns/awaits the returned read independently of image rendering.</summary>
    public Task SelectAsync(WorkFolderKey key, int id)
        => SelectContextAsync(new WorkDocumentContext(key), id);

    /// <summary>Captures a work/catalog context; every queued page revalidates it without marking messages read.</summary>
    public Task SelectContextAsync(DocumentReadContext context, int id, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        folder = context; documentId = id; return LoadAsync(0, cancellationToken);
    }

    /// <summary>Refreshes the visible message page without moving paging; the notification owner's phase token cancels and invalidates late reads.</summary>
    public Task RefreshCurrentAsync(CancellationToken cancellationToken = default) => LoadAsync(Offset, cancellationToken);
    /// <summary>Hides and cancels, or reloads the last selection when the user reopens the panel.</summary>
    public Task SetVisibleAsync(bool visible)
        => SetVisibleAsync(visible,default);
    /// <summary>Owner-phase visibility; cancels only the queued passive read, never a read mark or message write.</summary>
    public Task SetVisibleAsync(bool visible,CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        IsVisible = visible; return LoadAsync(0,cancellationToken);
    }
    /// <summary>Changes pages only at known boundaries; one queue consumer bounds provider concurrency.</summary>
    public Task ChangePageAsync(int direction) => !IsBusy && direction == 1 && HasMore ? LoadAsync(Offset + 100)
        : !IsBusy && direction == -1 && Offset >= 100 ? LoadAsync(Offset - 100) : Task.CompletedTask;
    /// <summary>Clears selection immediately on archive navigation or multiple selection.</summary>
    public void Clear() { folder = null; documentId = 0; Cancel(); Status = "Выберите один документ."; Changed(); }
    /// <summary>Cancels active and queued work, invalidating results even when a dependency ignores cancellation.</summary>
    public void Cancel()
    {
        revision++; active?.Cancellation.Cancel();
        while (queue.Reader.TryRead(out var pending)) { pending.Completion.TrySetResult(); pending.Cancellation.Dispose(); }
        Items = []; HasMore = false; IsBusy = false; Status = "Загрузка сообщений отменена."; Changed();
    }
    /// <summary>Invalidates previous work and replaces the single pending slot; hidden/empty context completes without provider I/O.</summary>
    private Task LoadAsync(int offset, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Cancel(); Offset = offset;
        if (!IsVisible || folder is null) { Status = "Выберите один документ."; Changed(); return Task.CompletedTask; }
        var job = new Job(revision, folder, documentId, new(offset), CancellationTokenSource.CreateLinkedTokenSource(cancellationToken), new(TaskCreationOptions.RunContinuationsAsynchronously));
        IsBusy = true; Status = "Загрузка сообщений…";
        if (!queue.Writer.TryWrite(job)) throw new InvalidOperationException("Message queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return job.Completion.Task;
    }
    /// <summary>Serially owns provider reads and job resources on the captured context; only the current revision can publish state.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            active = job;
            try
            {
                int offsetBefore = utcOffsetHours();
                var page = await browser.LoadInContextAsync(job.Folder, job.DocumentId, job.Page, job.Cancellation.Token);
                if (job.Revision != revision || disposed || job.Cancellation.IsCancellationRequested) continue;
                // A clock-basis change during the dependency call is not enough evidence for a color comparison.
                observedOffset = offsetBefore == utcOffsetHours() ? offsetBefore : null;
                Items = page?.Items ?? []; HasMore = page?.HasMore ?? false;
                Status = page is null ? "Документ больше недоступен. Обновите архив."
                    : Items.Count == 0 ? "Нет сообщений." : $"Сообщения {Offset + 1}–{Offset + Items.Count}";
            }
            catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (job.Revision == revision && !disposed)
                    Status = error is TimeoutException ? "Время ожидания сообщений истекло. Повторите выбор документа."
                        : "Не удалось загрузить сообщения. Повторите выбор документа.";
            }
            finally
            {
                active = null; job.Cancellation.Dispose();
                if (job.Revision == revision) { IsBusy = false; Changed(); }
                job.Completion.TrySetResult();
            }
        }
    }
    private void Changed() { UpdateDisplayRows(); PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Owned by ArchiveViewModel; drains accepted work before the window disposes its diagnostics.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        disposed = true; Cancel(); queue.Writer.TryComplete();
        if (consumer is not null) await consumer;
    }
    private sealed record Job(long Revision, DocumentReadContext Folder, int DocumentId, PageRequest Page,
        CancellationTokenSource Cancellation, TaskCompletionSource Completion);
}
