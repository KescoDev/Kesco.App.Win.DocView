using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Captured action of the owned mailing-list editor; deletion has an explicit confirmation view.</summary>
public enum MailingListEditMode
{
    /// <summary>No draft or confirmation is open.</summary>
    None,
    /// <summary>Creates a list owned by the current operator.</summary>
    Create,
    /// <summary>Replaces name and members, preserving sharing grants.</summary>
    Members,
    /// <summary>Replaces sharing grants, preserving name and members.</summary>
    Sharing,
    /// <summary>Requests an explicit affirmative deletion confirmation.</summary>
    Delete
}

/// <summary>MVVM owner of the list manager, employee picker and one child edit/confirmation workflow.</summary>
/// <remarks>Called on the presentation context. A capacity-one Channel has one consumer and one accepted operation;
/// concurrent button repeats share its task, and the view disables conflicting inputs. No polling/timers.
/// Provider writes never retry; unknown outcomes require explicit refresh. Closing an editor cancels/drains its
/// active operation, while closing the manager drains the consumer. The parent window owns this controller.</remarks>
public sealed class MailingListViewModel(MailingListService service, bool sortByAuthor = false) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task active = Task.CompletedTask;
    private Task? consumer, disposal;
    private bool disposed;
    private int? capturedId;
    /// <summary>Bounded manager page, replaced only after an observed provider result.</summary>
    public IReadOnlyList<MailingListSummary> Lists { get; private set; } = [];
    /// <summary>Selected list details; viewing a shared list grants no edit capability.</summary>
    public MailingListDetails? Details { get; private set; }
    /// <summary>Explicit editor state, independent of WPF window lifetime.</summary>
    public MailingListEditMode Mode { get; private set; }
    /// <summary>Unnormalized edit draft, preserved after validation/provider errors.</summary>
    public string Name { get; set; } = "";
    /// <summary>Draft members or sharing recipients; only explicit Add/Remove changes this set.</summary>
    public ObservableCollection<MessageEmployee> Employees { get; } = [];
    /// <summary>Bounded employee-picker result, never the complete directory.</summary>
    public IReadOnlyList<MessageEmployee> SearchResults { get; private set; } = [];
    /// <summary>Captured search expression of the displayed page.</summary>
    public string SearchText { get; private set; } = "";
    /// <summary>Manager page offset in a stable provider order.</summary>
    public int Offset { get; private set; }
    /// <summary>Search page offset in a stable provider order.</summary>
    public int SearchOffset { get; private set; }
    /// <summary>Indicates another manager page.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Indicates another employee page.</summary>
    public bool SearchHasMore { get; private set; }
    /// <summary>Current manager ordering; persisted preference belongs to B19.</summary>
    public bool SortByAuthor { get; private set; } = sortByAuthor;
    /// <summary>A new detached manager adopts confirmed ordering; open editors stay independent.</summary>
    public void ConfigureInitialSort(bool value)
    { if (consumer is not null || disposed) throw new InvalidOperationException("MailingManagerAlreadyStarted"); SortByAuthor = value; }
    /// <summary>One accepted operation owns mutable state; repeated commands share its task.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Unknown write outcome prevents another mutation until explicit successful manager refresh.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Confirmed result survives a late cancellation and tells the view it may close the child editor.</summary>
    public bool LastWriteSucceeded { get; private set; }
    /// <summary>Safe status/error text; never contains SQL, credentials or provider exception text.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Raised on the owning presentation context for passive views.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Refreshes visible lists, clears stale details and resolves the uncertain-write gate without replaying any write.</summary>
    public Task RefreshAsync(int offset = 0, bool? sortByAuthor = null)
    {
        if (Mode != MailingListEditMode.None) return Task.CompletedTask;
        var page = new PageRequest(offset); bool order = sortByAuthor ?? SortByAuthor;
        return Submit(async token =>
        {
            var result = await service.ListAsync(page, order, token); token.ThrowIfCancellationRequested();
            Lists = result.Items; HasMore = result.HasMore; Offset = offset; SortByAuthor = order; Details = null; RequiresRefresh = false; Status = $"Списки: {Lists.Count}.";
        });
    }
    /// <summary>Loads the clicked list lazily; the manager disables further selection until this task completes.</summary>
    public Task SelectAsync(int id)
    {
        if (Mode != MailingListEditMode.None) return Task.CompletedTask;
        return Submit(async token => { Details = null; Details = await service.GetAsync(id, token); Status = Details is null ? "Список больше недоступен." : $"Участников: {Details.Members.Count}."; });
    }
    /// <summary>Starts an empty, local draft without writing; the composer may supply its explicitly selected recipients.</summary>
    public void BeginCreate(IEnumerable<MessageEmployee>? initial = null)
    {
        if (!CanBegin()) return; capturedId = null; Name = ""; SetEmployees(initial ?? []); Mode = MailingListEditMode.Create; ResetEditor(); Changed();
    }
    /// <summary>Rechecks visibility and owner capability before capturing edit/share/delete context.</summary>
    public Task BeginAsync(int id, MailingListEditMode mode)
    {
        if (IsBusy) return active;
        if (!CanBegin() || mode is not (MailingListEditMode.Members or MailingListEditMode.Sharing or MailingListEditMode.Delete)) return Task.CompletedTask;
        return Submit(async token =>
        {
            var details = await service.GetAsync(id, token); token.ThrowIfCancellationRequested();
            if (details?.List.CanEdit != true) { Status = "Изменять список может только его владелец."; return; }
            Details = details; capturedId = id; Name = details.List.Name; SetEmployees(mode == MailingListEditMode.Sharing ? details.SharedWith : details.Members);
            Mode = mode; ResetEditor();
        });
    }
    /// <summary>Searches only on explicit query/page actions, using the same serialized queue as the editor.</summary>
    public Task SearchAsync(string query, int offset = 0)
    {
        if (Mode is MailingListEditMode.None or MailingListEditMode.Delete) return Task.CompletedTask;
        var page = new PageRequest(offset);
        return Submit(async token =>
        { var result = await service.SearchAsync(query, page, token); token.ThrowIfCancellationRequested(); SearchText = query; SearchOffset = offset; SearchResults = result.Items; SearchHasMore = result.HasMore; });
    }
    /// <summary>Adds a selected directory identity once, preserving members already absent from the current directory filter.</summary>
    public void AddEmployee(MessageEmployee employee)
    {
        if (disposed || IsBusy || Mode is MailingListEditMode.None or MailingListEditMode.Delete) return;
        if (!SearchResults.Any(x => x.Id == employee.Id) || Employees.Any(x => x.Id == employee.Id)) return;
        Employees.Add(employee); Changed();
    }
    /// <summary>Removes draft recipients only after the child view's explicit confirmation; no database write occurs.</summary>
    public void RemoveEmployees(IEnumerable<int> ids, bool confirmed)
    {
        if (!confirmed || disposed || IsBusy || Mode is MailingListEditMode.None or MailingListEditMode.Delete) return;
        var selected = ids.ToHashSet(); foreach (var employee in Employees.Where(x => selected.Contains(x.Id)).ToArray()) Employees.Remove(employee); Changed();
    }
    /// <summary>Submits the captured draft once; delete requires a separate explicit affirmative confirmation.</summary>
    public Task SaveAsync(bool confirmDelete = false)
    {
        if (IsBusy) return active;
        if (disposed || RequiresRefresh || Mode == MailingListEditMode.None || Mode == MailingListEditMode.Delete && !confirmDelete) return Task.CompletedTask;
        var mode = Mode; var id = capturedId; var name = Name; var members = Employees.Select(x => x.Id).ToArray();
        return Submit(async token =>
        {
            bool saved = mode switch
            {
                MailingListEditMode.Create or MailingListEditMode.Members => await service.SaveAsync(id, name, members, token) is not null,
                MailingListEditMode.Sharing => await service.ShareAsync(id!.Value, members, token),
                MailingListEditMode.Delete => await service.DeleteAsync(id!.Value, token),
                _ => false
            };
            // Confirmation is retained before any cancellation-sensitive refresh; closing the editor performs no second write.
            LastWriteSucceeded = saved; Status = saved ? "Изменения сохранены." : "Список недоступен или право владельца утрачено. Обновите список.";
            if (!saved) RequiresRefresh = true;
        }, true);
    }
    /// <summary>Cancels and observes an editor's outstanding task before releasing its captured draft.</summary>
    public async Task CloseEditorAsync()
    {
        current?.Cancel(); await active; Mode = MailingListEditMode.None; capturedId = null; Employees.Clear(); SearchResults = []; Changed();
    }
    /// <summary>Explicit cancellation never retries or discards a confirmed save.</summary>
    public void Cancel() => current?.Cancel();
    private bool CanBegin() => !disposed && !IsBusy && !RequiresRefresh && Mode == MailingListEditMode.None;
    private void ResetEditor() { Status = ""; LastWriteSucceeded = false; SearchResults = []; SearchText = ""; SearchOffset = 0; SearchHasMore = false; }
    private void SetEmployees(IEnumerable<MessageEmployee> employees)
    { Employees.Clear(); foreach (var employee in employees.DistinctBy(x => x.Id)) Employees.Add(employee); }
    /// <summary>Accepts one observed task; its consumer owns cancellation disposal, errors and state notifications.</summary>
    private Task Submit(Func<CancellationToken, Task> action, bool write = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active;
        IsBusy = true; if (write) LastWriteSucceeded = false;
        current = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        if (!queue.Writer.TryWrite(new(action, write, current, completion))) throw new InvalidOperationException("Mailing queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            try { await job.Action(job.Cancellation.Token); }
            catch (ArgumentException error) { Status = error.Message; }
            catch (OperationCanceledException) { if (job.Write) RequiresRefresh = true; Status = job.Write ? "Запись отменена; результат требует обновления." : "Чтение отменено."; }
            catch (Exception) { if (job.Write) RequiresRefresh = true; Status = job.Write ? "Запись не подтверждена. Закройте редактор и обновите список перед новой записью." : "Не удалось загрузить списки или сотрудников."; }
            finally { current = null; job.Cancellation.Dispose(); IsBusy = false; Changed(); job.Completion.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Stops producers, cancels active I/O and drains the sole consumer before its parent window is released.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
    private sealed record Job(Func<CancellationToken, Task> Action, bool Write, CancellationTokenSource Cancellation, TaskCompletionSource Completion);
}
