using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owned B05.04 immediate grant or membership command workflow, called by one modeless WPF child.</summary>
/// <remarks>One bounded Channel (capacity 1), one presentation-context consumer, no timers/retries.
/// Duplicate active commands share a Task. Close cancels I/O and drains accepted work. Confirmed membership
/// receipts enter shared-origin history before refresh; uncertain writes require explicit successful reconciliation.</remarks>
public sealed class SharedFolderCommandsViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SharedFolderService service;
    private readonly WorkHistoryViewModel? history;
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task? consumer, disposal; private Task active = Task.CompletedTask; private bool closed;
    /// <summary>Captures exactly one owner-management or shared-membership scope; capabilities are rechecked by providers.</summary>
    public SharedFolderCommandsViewModel(SharedFolderService service, WorkFolderKey? ownerFolder = null, SharedFolderKey? sharedFolder = null, WorkHistoryViewModel? history = null)
    { if ((ownerFolder is null) == (sharedFolder is null) || ownerFolder is { FolderId: null }) throw new ArgumentException("Choose one non-root command scope."); this.service = service; OwnerFolder = ownerFolder; SharedFolder = sharedFolder; this.history = history; }
    /// <summary>Actual-owner non-root identity; null in incoming membership workflow.</summary>
    public WorkFolderKey? OwnerFolder { get; }
    /// <summary>Incoming shared folder; null in actual-owner grant workflow.</summary>
    public SharedFolderKey? SharedFolder { get; }
    /// <summary>Rechecked recipient properties; a ReadOnly snapshot never enables membership commands.</summary>
    public SharedFolder? CurrentSharedFolder { get; private set; }
    /// <summary>Last authorized direct owner snapshot; unavailable/error never turns old rows into write authority.</summary>
    public IReadOnlyList<SharedFolderGrant> Grants { get; private set; } = [];
    /// <summary>One command owns the queue/Task.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Unknown write outcome blocks new writes until explicit successful read.</summary>
    public bool IsUncertain { get; private set; }
    /// <summary>Last read confirmed current command authority; providers recheck it on every write.</summary>
    public bool Available { get; private set; }
    /// <summary>Safe command outcome.</summary>
    public string Status { get; private set; } = "Загрузка…";
    /// <summary>Owner re-reads the workspace after any attempted write, including an uncertain outcome.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>Confirmed command version helps Views clear detached inputs only after success.</summary>
    public int CommittedVersion { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Explicit authority/state reconciliation, never an automatic write retry.</summary>
    public Task LoadAsync() => Enqueue(async ct =>
    {
        if (OwnerFolder is { } own)
        { var rows = await service.ReadGrantsAsync(own, ct); Available = rows is not null; Grants = rows ?? []; }
        else { var rows = await service.ReadFoldersAsync(ct); CurrentSharedFolder = rows.SingleOrDefault(x => x.Key == SharedFolder); Available = CurrentSharedFolder?.Access == SharedFolderAccess.FullAccess; }
        if (Available) IsUncertain = false; Status = Available ? "Данные обновлены." : CurrentSharedFolder is not null ? "Доступ только на чтение." : "Папка или необходимое разрешение недоступны.";
    }, false);
    /// <summary>Adds selected recipients with default ReadOnly, skipping existing direct grants rather than downgrading them.</summary>
    public Task AddRecipientsAsync(IReadOnlyList<int> recipients)
    {
        var ids = recipients.Distinct().ToArray(); if (ids.Length is < 1 or > 100 || ids.Any(x => x <= 0)) throw new ArgumentException("Invalid recipients.");
        var edits = ids.Where(id => Grants.All(x => x.RecipientId != id)).Select(id => new SharedGrantEdit(id, SharedFolderAccess.ReadOnly, null)).ToArray();
        return edits.Length == 0 ? Task.CompletedTask : EditAsync(edits);
    }
    /// <summary>Translates a detached lookup's serialized IDs in Core; malformed selection never partially edits grants.</summary>
    public Task AddRecipientSelectionAsync(string selection)
    {
        if (!IdentityInput.TryParse(selection, 100, out var ids, out _)) { Status = "Выберите от 1 до 100 сотрудников с положительными кодами."; Changed(); return Task.CompletedTask; }
        return AddRecipientsAsync(ids);
    }
    /// <summary>Changes captured direct grants through original individual commands; later failure may leave a confirmed prefix.</summary>
    public Task SetAccessAsync(IReadOnlyList<SharedFolderGrant> selection, SharedFolderAccess access) => EditAsync(Capture(selection).Select(x => new SharedGrantEdit(x.RecipientId, access, x)).ToArray());
    /// <summary>Called only after the View explicitly confirms removal; archive/memberships are unaffected.</summary>
    public Task RemoveAsync(IReadOnlyList<SharedFolderGrant> selection) => EditAsync(Capture(selection).Select(x => new SharedGrantEdit(x.RecipientId, null, x)).ToArray());
    private SharedFolderGrant[] Capture(IReadOnlyList<SharedFolderGrant> selected)
    { var result = selected.ToArray(); if (result.Length is < 1 or > 100 || result.Select(x => x.Id).Distinct().Count() != result.Length || result.Any(x => !Grants.Any(row => ReferenceEquals(row, x)))) throw new ArgumentException("Selection does not belong to the current grants."); return result; }
    private Task EditAsync(SharedGrantEdit[] edits) => Enqueue(async ct =>
    {
        if (OwnerFolder is not { } folder) throw new InvalidOperationException("No owner scope.");
        NeedsRefresh = true; var result = await service.EditGrantsAsync(folder, edits, ct);
        if (result.Outcome is SharedGrantOutcome.Completed or SharedGrantOutcome.Unchanged) { Grants = result.Grants; CommittedVersion++; Status = result.Outcome == SharedGrantOutcome.Unchanged ? "Права уже соответствуют выбранным." : "Общий доступ обновлён."; }
        else { Available = false; Status = result.Outcome == SharedGrantOutcome.Stale ? "Права изменены другим клиентом. Обновите список." : result.Outcome == SharedGrantOutcome.Duplicate ? "Сотрудник уже добавлен. Обновите список." : "Папка или сотрудник недоступны."; }
    }, true);
    /// <summary>Adds/removes a captured shared-folder batch; root/end-work/read-message effects are impossible here.</summary>
    public Task ChangeAsync(IReadOnlyList<int> documentIds, bool present)
    {
        if (SharedFolder is not { } folder) throw new InvalidOperationException("No shared scope."); var ids = documentIds.Distinct().ToArray();
        if (ids.Length is < 1 or > 100 || ids.Any(x => x <= 0)) throw new ArgumentException("Choose 1–100 document identities.");
        return Enqueue(async ct =>
        {
            NeedsRefresh = true; var receipt = await service.ChangeAsync(folder, ids.Select(x => new WorkMembershipChange(x, folder.Membership, present)).ToArray(), ct);
            if (receipt is null) { Available = false; Status = "Общий доступ или документ больше недоступны. Изменений нет."; return; }
            history?.RecordShared(folder, receipt); CommittedVersion++; Status = $"Добавлено: {receipt.Added}; удалено из папки: {receipt.Removed}.";
        }, true);
    }
    private Task Enqueue(Func<CancellationToken, Task> operation, bool write)
    {
        ObjectDisposedException.ThrowIf(closed, this); if (IsBusy) return active; if (write && (!Available || IsUncertain)) return Task.CompletedTask;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task; IsBusy = true;
        if (!queue.Writer.TryWrite(new(operation, write, completion))) throw new InvalidOperationException("Shared command queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); current = cancellation;
            try { await job.Operation(cancellation.Token); }
            catch (SharedFolderException error) when (job.Write)
            {
                IsUncertain = error.MayHaveCommitted || error.ConfirmedCount > 0; Available = false;
                Status = error.ConfirmedCount > 0 ?
                    $"Подтверждено операций: {error.ConfirmedCount}. Общий результат не подтверждён. Обновите данные перед повторным действием." :
                    "Результат записи не подтверждён. Обновите данные перед повторным действием.";
            }
            catch (Exception) { if (job.Write) IsUncertain = true; Available = false; Status = job.Write ? "Результат записи не подтверждён. Обновите данные перед повторным действием." : "Не удалось прочитать общий доступ. Обновите данные."; }
            finally { current = null; IsBusy = false; Changed(); job.Completion.TrySetResult(); }
        }
    }
    /// <summary>Cancels the current dependency request; it never issues a compensating/repeated write.</summary>
    public void CancelCurrent() => current?.Cancel();
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Called by the owning window before shared providers/history are released.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { closed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
    private sealed record Job(Func<CancellationToken, Task> Operation, bool Write, TaskCompletionSource Completion);
}
