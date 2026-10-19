using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>MVVM owner of rule list/editor/application state and its single asynchronous command queue.</summary>
/// <remarks>The owning View invokes on its presentation context and awaits commands. Capacity one, single
/// consumer; duplicate commands observe the active task. Child windows own detached drafts, not provider state.
/// Closing cancels active I/O and drains all accepted jobs. Confirmed changes enter shared history before
/// cancellable refresh; unknown writes require explicit reread and never retry automatically.</remarks>
public sealed class FolderRulesViewModel(WorkFolderKey destination, string caption, FolderRuleService service,
    ArchiveBrowser archive, WorkHistoryViewModel? history = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task? consumer, disposal;
    private Task active = Task.CompletedTask;
    private bool disposed;
    private FolderRuleApplyRequest? previewed;
    /// <summary>Captured owner/folder identity; navigation elsewhere cannot redirect this workflow.</summary>
    public WorkFolderKey Destination { get; } = destination;
    /// <summary>Source caption for recognizable window titles, never used as an identity.</summary>
    public string Caption { get; } = caption;
    /// <summary>One virtualized list page; no whole-table read or visual object is retained.</summary>
    public IReadOnlyList<FolderRuleSnapshot> Items { get; private set; } = [];
    /// <summary>Current rule page offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Look-ahead indicates a subsequent rule page.</summary>
    public bool HasMore { get; private set; }
    /// <summary>One queue command owns the state.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>An unconfirmed write blocks new mutations until an explicit successful list read.</summary>
    public bool IsUncertain { get; private set; }
    /// <summary>Safe actionable state/error message for the owning View.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Current detached editor, or null after confirmed save/cancel.</summary>
    public FolderRuleEditDraft? Editor { get; private set; }
    /// <summary>Complete rule revision captured when the scope window opens.</summary>
    public FolderRuleSnapshot? Applying { get; private set; }
    /// <summary>Authorized same-owner scope choices, loaded only when the application dialog opens.</summary>
    public IReadOnlyList<FolderDestination> Sources { get; private set; } = [];
    /// <summary>Last advisory result, invalidated by every scope change.</summary>
    public FolderRulePreview? Preview { get; private set; }
    /// <summary>Monotonic confirmed save marker, retained even if a follow-up page read fails.</summary>
    public long SavedVersion { get; private set; }
    /// <summary>Monotonic completion marker, including an explicit server acknowledgement without exact undo transitions.</summary>
    public long AppliedVersion { get; private set; }
    /// <summary>Main workspace must refresh after a confirmed or unknown membership write.</summary>
    public bool NeedsWorkspaceRefresh { get; private set; }
    /// <summary>Observed by the owning list/editor/scope Views on the same context.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Explicit reread also reconciles an uncertain rule write; a failed read cannot clear uncertainty.</summary>
    public Task LoadAsync(int offset = 0) => Enqueue(false, async token =>
    {
        var page = await service.ReadAsync(Destination, new(offset), token);
        if (page is null) { Items = []; HasMore = false; Status = "Папка недоступна. Закройте окно и обновите дерево."; return; }
        Items = page.Items; Offset = offset; HasMore = page.HasMore; IsUncertain = false;
        Status = $"Правил на странице: {Items.Count}.";
    });
    /// <summary>Creates one draft from a current visible rule, without any storage mutation.</summary>
    public FolderRuleEditDraft BeginEdit(FolderRuleSnapshot? rule = null)
    {
        RequireIdle(); if (Editor is not null || Applying is not null) throw new InvalidOperationException("A child workflow is open.");
        if (rule is not null && !Items.Any(x => ReferenceEquals(x, rule))) throw new ArgumentException("Rule is not in the current page.");
        Editor = new(rule); Status = ""; Changed(); return Editor;
    }
    /// <summary>Discards only the matching detached draft, after its accepted command has drained.</summary>
    public void CancelEdit(FolderRuleEditDraft draft) { if (!IsBusy && ReferenceEquals(Editor, draft)) { Editor = null; Changed(); } }
    /// <summary>Captures UI intent before enqueue; save alone never changes work placements.</summary>
    public Task SaveAsync(FolderRuleEditDraft draft)
    {
        if (!ReferenceEquals(Editor, draft)) throw new ArgumentException("Editor is no longer owned.");
        FolderRuleDefinition definition;
        try { definition = draft.Capture(); } catch (ArgumentException error) { Status = error.Message; Changed(); return Task.CompletedTask; }
        return Enqueue(true, async token =>
        {
            var result = await service.SaveAsync(Destination, definition, draft.Original, token);
            Status = Outcome(result.Outcome);
            if (result.Outcome is not (FolderRuleOutcome.Completed or FolderRuleOutcome.Unchanged)) return;
            SavedVersion++; Editor = null;
            var page = await service.ReadAsync(Destination, new(Offset), token);
            if (page is not null) { Items = page.Items; HasMore = page.HasMore; }
        });
    }
    /// <summary>Captures the confirmed selection; partial source deletions quarantine writes until explicit reload.</summary>
    public Task DeleteAsync(IReadOnlyList<FolderRuleSnapshot> selected)
    {
        RequireIdle(); if (selected.Any(x => !Items.Any(r => ReferenceEquals(x, r)))) throw new ArgumentException("Stale selection.");
        var captured = selected.ToArray();
        return Enqueue(true, async token =>
        {
            var result = await service.DeleteAsync(captured, token); Status = Outcome(result.Outcome);
            if (result.Outcome != FolderRuleOutcome.Completed) return;
            var page = await service.ReadAsync(Destination, new(Offset), token);
            if (page is not null) { Items = page.Items; HasMore = page.HasMore; }
        });
    }
    /// <summary>Captures a rule then loads the authoritative same-owner source tree for the application dialog.</summary>
    public Task BeginApplyAsync(FolderRuleSnapshot rule)
    {
        RequireIdle(); if (Editor is not null || Applying is not null || !Items.Any(x => ReferenceEquals(x, rule))) throw new ArgumentException("Rule is not available.");
        Applying = rule; InvalidatePreview();
        return Enqueue(false, async token =>
        {
            var workspace = await archive.LoadWorkspaceAsync(token);
            if (!workspace.Employees.Any(e => e.Id == Destination.EmployeeId) || !workspace.Folders.Any(f => f.Key == Destination))
            { Sources = []; Status = "Папка недоступна."; return; }
            var children = workspace.Folders.Where(x => x.Key.EmployeeId == Destination.EmployeeId).ToLookup(x => x.ParentId);
            var result = new List<FolderDestination>(); var pending = new Stack<FolderDestination>(); pending.Push(new(new(Destination.EmployeeId), "В работе"));
            while (pending.TryPop(out var node))
            {
                if (node.Key != Destination) result.Add(node);
                foreach (var child in children[node.Key.FolderId].Reverse()) pending.Push(new(child.Key, node.Caption + " / " + child.Name));
            }
            Sources = result.AsReadOnly(); Status = "Выберите исходную папку и выполните предварительный просмотр.";
        });
    }
    /// <summary>Every scope edit invalidates the previous advisory result; it cannot authorize a different application.</summary>
    public void InvalidatePreview() { previewed = null; Preview = null; Changed(); }
    /// <summary>Preview does not mutate work or history.</summary>
    public Task PreviewAsync(WorkFolderKey source, bool includeSubfolders)
    {
        var request = CaptureApply(source, includeSubfolders); InvalidatePreview();
        return Enqueue(false, async token =>
        {
            Preview = await service.PreviewAsync(request, token);
            previewed = Preview.Outcome == FolderRuleOutcome.Completed ? request : null;
            Status = Preview.Outcome == FolderRuleOutcome.Completed ? $"Найдено: {Preview.Matched}; добавить: {Preview.WouldAdd}; убрать из корня: {Preview.WouldRemoveRoot}." : Outcome(Preview.Outcome);
            if (Preview.Outcome == FolderRuleOutcome.Completed && Preview.UsesAuthorizedViewScope)
                Status += " Сервер использует все доступные рабочие пространства; корень и вложенные папки могут затронуть другие пространства.";
        });
    }
    /// <summary>Whether the exact scope has a successful preview and may be explicitly applied.</summary>
    public bool CanApply(WorkFolderKey source, bool includeSubfolders) => !IsBusy && !IsUncertain && previewed is { } p && p.Source == source && p.IncludeSubfolders == includeSubfolders;
    /// <summary>Re-evaluates once and records actual history before any external workspace refresh.</summary>
    public Task ApplyAsync(WorkFolderKey source, bool includeSubfolders)
    {
        if (!CanApply(source, includeSubfolders)) return Task.CompletedTask;
        var request = CaptureApply(source, includeSubfolders);
        return Enqueue(true, async token =>
        {
            NeedsWorkspaceRefresh = true;
            var result = await service.ApplyAsync(request, token); Status = Outcome(result.Outcome);
            if (result.Outcome == FolderRuleOutcome.AppliedWithoutTransitionReceipt)
            {
                AppliedVersion++; Applying = null; InvalidatePreview();
                Status = "Правило выполнено сервером. Рабочий список будет обновлён; точное число изменений недоступно.";
                return;
            }
            if (result.Outcome != FolderRuleOutcome.Completed) { InvalidatePreview(); return; }
            history?.RecordBatch(result.Receipt!); AppliedVersion++; Applying = null; InvalidatePreview();
            Status = $"Правило применено: найдено {result.Matched}, добавлено {result.Receipt!.Added}, удалено из корня {result.Receipt.Removed}.";
        });
    }
    /// <summary>Closes the scope session only after any accepted preview/write has drained.</summary>
    public void CancelApply() { if (!IsBusy) { Applying = null; Sources = []; InvalidatePreview(); } }
    /// <summary>Observed per-command cancellation, including child close during a slow dependency call.</summary>
    public void CancelCurrent() => current?.Cancel();
    private FolderRuleApplyRequest CaptureApply(WorkFolderKey source, bool includeSubfolders)
    {
        if (Applying is null || !Sources.Any(x => x.Key == source)) throw new ArgumentException("Исходная папка недоступна.");
        return new(Applying, source, includeSubfolders);
    }
    private void RequireIdle()
    { ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy || IsUncertain) throw new InvalidOperationException("Refresh the rule list before editing."); }
    private Task Enqueue(bool write, Func<CancellationToken, Task> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active;
        if (write && IsUncertain) return Task.CompletedTask;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); active = done.Task; IsBusy = true;
        if (!queue.Writer.TryWrite(new(write, action, done))) throw new InvalidOperationException("Rule queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); current = operation;
            try { operation.Token.ThrowIfCancellationRequested(); await job.Action(operation.Token); }
            catch (ArgumentException error) { Status = error.Message; }
            catch (Exception error)
            {
                if (job.Write) IsUncertain = true;
                Status = error is OperationCanceledException ? "Операция отменена. Обновите список для проверки результата." :
                    error is FolderRuleException ? error.Message : "Операция не подтверждена. Обновите список перед повторным действием.";
            }
            finally { current = null; IsBusy = false; Changed(); job.Done.TrySetResult(); }
        }
    }
    /// <summary>Safe translated outcomes retain drafts for conflict resolution and never silently broaden a rule.</summary>
    public static string Outcome(FolderRuleOutcome outcome) => outcome switch
    {
        FolderRuleOutcome.Completed => "Операция выполнена.",
        FolderRuleOutcome.Unchanged => "Правило не изменилось.",
        FolderRuleOutcome.Unavailable => "Правило или папка недоступны. Обновите список.",
        FolderRuleOutcome.Stale => "Правило изменено другим пользователем. Сохранение отклонено; перечитайте правило.",
        FolderRuleOutcome.DuplicateName => "Другое правило в этой папке уже имеет такое название.",
        FolderRuleOutcome.DuplicateConditions => "Правило с такими условиями уже существует в этой папке.",
        FolderRuleOutcome.InvalidEncoding => "Текст нельзя сохранить в исходной кодировке БД без потери символов.",
        FolderRuleOutcome.InvalidReference => "Один из выбранных объектов удалён или недоступен.",
        FolderRuleOutcome.CapacityExceeded => "Область содержит слишком много совпадений. Выберите более узкую исходную папку.",
        FolderRuleOutcome.AppliedWithoutTransitionReceipt => "Правило выполнено сервером; обновите рабочий список.",
        _ => "Неизвестный результат операции."
    };
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Completes producers, cancels active I/O and awaits the consumer before releasing its cancellation source.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
    private sealed record Job(bool Write, Func<CancellationToken, Task> Action, TaskCompletionSource Done);
}
