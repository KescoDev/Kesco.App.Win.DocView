using System.ComponentModel;
using System.Globalization;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>MVC owner of the ID-search editor and paged persisted found results, reusable by any UI framework.</summary>
/// <remarks>One capacity-one queue/consumer, started on the owning presentation context; caller awaits every
/// command. Duplicate actions share the accepted task. Mutation errors require explicit read reconciliation before
/// another search. Close cancels/drains I/O. A confirmed receipt is retained across late cancellation; no auto retry.</remarks>
public sealed class FoundSearchController(FoundSearchService service) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Channel<Func<CancellationToken, Task>> queue = Channel.CreateBounded<Func<CancellationToken, Task>>(1);
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task? consumer, disposal;
    private Task active = Task.CompletedTask;
    private TaskCompletionSource? completion;
    private bool disposed;
    /// <summary>Only the current page, never the full found set.</summary>
    public IReadOnlyList<FoundDocument> Items { get; private set; } = [];
    /// <summary>Zero-based current page offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Look-ahead indicator for next-page navigation.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Whether an accepted command owns the queue.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Unknown/failed write requires refresh before another mutation.</summary>
    public bool RequiresReconciliation { get; private set; }
    /// <summary>Last observed confirmed write, preserved when a later page read fails.</summary>
    public FoundSearchReceipt? Receipt { get; private set; }
    /// <summary>Safe visible result/cancellation/error state.</summary>
    public string Status { get; private set; } = "Введите коды документов через запятую.";
    /// <summary>Controller-side availability; disabling a UI control alone is insufficient.</summary>
    public bool CanSearch => !disposed && !IsBusy && !RequiresReconciliation;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Validates explicit ID input, captures one request and atomically changes the persisted set.</summary>
    public Task SearchAsync(string text, FoundSearchMode mode)
    {
        if (IsBusy) return active;
        if (!CanSearch) return Task.CompletedTask;
        FoundIdSearch request;
        try
        {
            if (text.Length > 110000) throw new ArgumentException("Input exceeds editor capacity.");
            var parts = text.Split(',');
            var ids = parts.Select(part => int.Parse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
            request = new(ids, mode);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        { Status = "Укажите положительные коды через запятую (не более 10000)."; Changed(); return Task.CompletedTask; }
        return Submit(async token =>
        {
            RequiresReconciliation = true; Receipt = null;
            Receipt = await service.SearchAsync(request, token);
            await ReadPageAsync(0, token);
            Status = Receipt is null ? "Текущий сотрудник не определён. Поиск не выполнен." : $"Найденные обновлены: {Receipt.Count}.";
        });
    }
    /// <summary>Explicit authoritative read, also clears the uncertain-write guard only after successful completion.</summary>
    public Task RefreshAsync() => Submit(token => ReadPageAsync(Offset, token));
    /// <summary>Moves through bounded results; does not rerun or change search criteria.</summary>
    public Task ChangePageAsync(int direction)
    {
        if (IsBusy) return active;
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (direction < 0 && Offset == 0 || direction > 0 && !HasMore) return Task.CompletedTask;
        int next = direction < 0 ? Math.Max(0, Offset - 100) : checked(Offset + 100);
        return Submit(token => ReadPageAsync(next, token));
    }
    /// <summary>Cancels the current dependency; it never retries a possibly committed search.</summary>
    public void Cancel() => current?.Cancel();

    /// <summary>Publishes a validated page only after successful read; this is the recovery point for uncertain writes.</summary>
    private async Task ReadPageAsync(int offset, CancellationToken token)
    {
        var page = await service.ReadAsync(new(offset), token);
        Items = page.Items; Offset = offset; HasMore = page.HasMore; RequiresReconciliation = false;
        Status = Items.Count == 0 ? "Найденных документов нет." : $"Найденные: {Offset + 1}–{Offset + Items.Count}.";
    }
    /// <summary>Captures one observed command; repeated invocations share its completion instead of another write.</summary>
    private Task Submit(Func<CancellationToken, Task> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        IsBusy = true; completion = new(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        if (!queue.Writer.TryWrite(action)) throw new InvalidOperationException("Found queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    /// <summary>Single presentation-context consumer; observes errors/cancellation and completes each accepted task.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var action in queue.Reader.ReadAllAsync())
        {
            var accepted = completion!; current = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            try { await action(current.Token); }
            catch (OperationCanceledException) { Status = "Операция отменена. Обновите результаты перед повтором поиска."; }
            catch (Exception) { Status = "Не удалось выполнить операцию. Обновите результаты; повтор автоматически не выполняется."; }
            finally { current.Dispose(); current = null; IsBusy = false; Changed(); accepted.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Stops new commands, cancels and observes the sole consumer before releasing its lifetime token.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
