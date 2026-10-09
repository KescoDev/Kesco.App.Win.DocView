using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One editable recipient row; subscriber rows cannot be removed, and personal text is independent of the common selection.</summary>
public sealed class MessageRecipientRow(MessageEmployee employee, bool subscriber, bool selected) : INotifyPropertyChanged
{
    private bool common = selected; private string personal = "";
    /// <summary>Stable employee identity used for the eventual transaction check.</summary>
    public int Id => employee.Id;
    /// <summary>Localized name shown in the recipient list, never used for authorization.</summary>
    public string Name => employee.Name;
    /// <summary>Original document subscriber rows remain visible even when unchecked.</summary>
    public bool Subscriber => subscriber;
    /// <summary>Whether this employee receives the common message; the operator can explicitly select themselves.</summary>
    public bool Common { get => common; set { common = value; PropertyChanged?.Invoke(this, new(nameof(Common))); } }
    /// <summary>Personal draft, available only for a single-document composer.</summary>
    public string PersonalText { get => personal; set { personal = value; PropertyChanged?.Invoke(this, new(nameof(PersonalText))); } }
    /// <summary>Observed by programmatic WPF bindings.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>MVVM controller for one captured send dialog, its recipient picker, lists and one send attempt.</summary>
/// <remarks>One capacity-one Channel consumer runs on the owning presentation context. Duplicate commands share
/// the current task; inputs are captured before enqueue. Close cancels and drains accepted I/O without polling.
/// Confirmed/uncertain sends cannot be repeated from this draft. A known pre-write access loss permits correction.</remarks>
public sealed class MessageSendViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly WorkFolderKey? source; private readonly int[] documents;
    private readonly CapturedMessageDocumentSelection? capture;
    private readonly MessageDocumentSelectionController? selectionAuthority;
    private readonly Func<IReadOnlyList<int>, CancellationToken, Task<IReadOnlyList<LookupEntry>>>? launchEmployees;
    private ComposeMessageLaunch? launchDraft;
    private bool personalMessagesEnabled = true;
    /// <summary>Captures the operator's local single-document preference before opening the draft.</summary>
    public void ConfigurePersonalMessages(bool enabled)
    { if (consumer is not null || disposed) throw new InvalidOperationException("MessageDraftAlreadyStarted"); personalMessagesEnabled = enabled; }
    private readonly MessageComposeService compose; private readonly MessageSendService sender; private readonly MailingListService mailing;
    private readonly Channel<Func<CancellationToken, Task>> queue = Channel.CreateBounded<Func<CancellationToken, Task>>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource lifetime = new(); private Task? consumer, disposal; private Task active = Task.CompletedTask;
    private TaskCompletionSource? completion; private bool disposed;
    /// <summary>Captures context before navigation can change the send/removal destination.</summary>
    public MessageSendViewModel(WorkFolderKey source, IReadOnlyList<int> documents, MessageComposeService compose, MessageSendService sender, MailingListService mailing)
    { this.source = source; this.documents = documents.ToArray(); this.compose = compose; this.sender = sender; this.mailing = mailing; }
    /// <summary>Captures a source-neutral selection and its actual read/actor authority.</summary>
    public MessageSendViewModel(CapturedMessageDocumentSelection capture, MessageDocumentSelectionController authority,
        MessageComposeService compose, MessageSendService sender, MailingListService mailing,
        Func<IReadOnlyList<int>, CancellationToken, Task<IReadOnlyList<LookupEntry>>>? launchEmployees = null)
    {
        this.capture = capture; selectionAuthority = authority; source = capture.RemovalSource;
        documents = capture.DocumentIds.ToArray(); this.compose = compose; this.sender = sender; this.mailing = mailing; this.launchEmployees = launchEmployees;
    }
    /// <summary>Configures an authenticated launch draft before loading; never sends or adds invented employees.</summary>
    public void ConfigureLaunchDraft(ComposeMessageLaunch request)
    {
        request.Validate();
        if (disposed || consumer is not null || launchDraft is not null || documents.Length != 1 || documents[0] != request.DocumentId)
            throw new LegacyLaunchException("LaunchMessageDraftInvalid");
        if (!request.EmployeeIds.IsEmpty && launchEmployees is null) throw new LegacyLaunchException("LaunchMessageEmployeeAdapterUnavailable");
        launchDraft = request; CommonText = request.Message;
    }
    /// <summary>Removal belongs only to the actual captured Work source.</summary>
    public bool CanRemoveWork => source is not null;
    /// <summary>Observable draft rows; provider loads and explicit selection commands are the only producers.</summary>
    public ObservableCollection<MessageRecipientRow> Recipients { get; } = [];
    /// <summary>Plain draft body; the send use case owns normalization/validation.</summary>
    public string CommonText { get; set; } = "";
    /// <summary>Real current operator, independent of a substituted work-folder owner.</summary>
    public int CurrentEmployeeId { get; private set; }
    /// <summary>Legacy permits personal messages only for one selected document.</summary>
    public bool CanUsePersonal => documents.Length == 1 && personalMessagesEnabled;
    /// <summary>Captured current-operator preference, used by the archive after confirmed Send without removal.</summary>
    public bool GoToNext { get; private set; } = true;
    /// <summary>One accepted command owns state and UI inputs.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Unknown/partial commit requires reconciliation; there is no resend button on this draft.</summary>
    public bool RequiresReconciliation { get; private set; }
    /// <summary>Owning archive refreshes after any attempted send, including an uncertain result.</summary>
    public bool RequiresOwnerRefresh { get; private set; }
    /// <summary>Last complete/partial send result, retaining IDs but never exposing database exceptions.</summary>
    public MessageSendResult? Result { get; private set; }
    /// <summary>Edits are blocked during commands and after a confirmed or uncertain send.</summary>
    public bool CanEdit => !disposed && !IsBusy && CurrentEmployeeId > 0 && !RequiresReconciliation && Result?.Status != MessageSendStatus.Completed;
    /// <summary>Safe visible status, including partial preparation/dispatch counts.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Current bounded search page.</summary>
    public IReadOnlyList<MessageEmployee> SearchResults { get; private set; } = [];
    /// <summary>Search state used by explicit page buttons.</summary>
    public string SearchText { get; private set; } = "";
    /// <summary>Current search offset.</summary>
    public int SearchOffset { get; private set; }
    /// <summary>Whether another bounded employee page exists.</summary>
    public bool SearchHasMore { get; private set; }
    /// <summary>Current bounded list page, with members loaded only when explicitly chosen.</summary>
    public IReadOnlyList<MailingListSummary> Lists { get; private set; } = [];
    /// <summary>Current mailing-list offset.</summary>
    public int ListOffset { get; private set; }
    /// <summary>Whether another mailing-list page exists.</summary>
    public bool ListsHaveMore { get; private set; }
    /// <summary>Raised on the presentation context; the parent owns subscriptions and lifetime.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Initial lookup populates unchecked, nonremovable subscribers without marking or sending messages.</summary>
    public Task LoadAsync() => Submit(async token =>
    {
        CurrentEmployeeId = 0;
        if (capture is not null && !await selectionAuthority!.AuthorizeAsync(capture, token))
        { Status = "Документы или текущий сотрудник больше недоступны."; return; }
        var context = await compose.LoadAsync(documents, token); token.ThrowIfCancellationRequested();
        if (context is null || capture is not null && context.CurrentEmployeeId != capture.ActorId) { Status = "Документы или текущий сотрудник больше недоступны."; return; }
        GoToNext = context.GoToNext; Recipients.Clear();
        foreach (var employee in context.Subscribers) Recipients.Add(new(employee, true, false));
        if (launchDraft is { } seed)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
            foreach (var ids in seed.EmployeeIds.Chunk(100))
            {
                var employees = await launchEmployees!(ids, deadline.Token); deadline.Token.ThrowIfCancellationRequested();
                if (employees.Count != ids.Length || employees.Any(employee => !ids.Contains(employee.Id)) || employees.Select(employee => employee.Id).Distinct().Count() != ids.Length)
                    throw new LegacyLaunchException("LaunchMessageEmployeeUnavailable");
                foreach (int id in ids) Add(new(id, employees.Single(employee => employee.Id == id).Caption), context.CurrentEmployeeId);
            }
            if (seed.CheckAll) foreach (var recipient in Recipients) recipient.Common = recipient.Id != context.CurrentEmployeeId;
        }
        var lists = await mailing.ListAsync(new(), false, token); Lists = lists.Items; ListsHaveMore = lists.HasMore; ListOffset = 0;
        CurrentEmployeeId = context.CurrentEmployeeId;
        Status = "Выберите адресатов и введите сообщение.";
    });
    /// <summary>Explicit search/page event; no per-keystroke timer or full directory preload.</summary>
    public Task SearchAsync(string query, int offset = 0) => CanEdit ? Submit(async token =>
    { var page = await mailing.SearchAsync(query, new(offset), token); SearchText = query; SearchOffset = offset; SearchResults = page.Items; SearchHasMore = page.HasMore; }) : active;
    /// <summary>Loads another list page without changing the recipient draft.</summary>
    public Task ListsAsync(int offset) => CanEdit ? Submit(async token =>
    { var page = await mailing.ListAsync(new(offset), false, token); Lists = page.Items; ListOffset = offset; ListsHaveMore = page.HasMore; }) : active;
    /// <summary>Adds an employee from the current validated search results; duplicate selection rechecks only non-self common recipients.</summary>
    public void AddEmployee(int id) { if (CanEdit && SearchResults.FirstOrDefault(x => x.Id == id) is { } employee) { Add(employee); Changed(); } }
    /// <summary>Preserves subscriber/personal state while repeated non-self selection enables the common message, as in legacy.</summary>
    private void Add(MessageEmployee employee, int? actor = null)
    {
        int current = actor ?? CurrentEmployeeId;
        var existing = Recipients.FirstOrDefault(x => x.Id == employee.Id);
        if (existing is not null) { if (employee.Id != current) existing.Common = true; return; }
        if (Recipients.Count >= 10000) throw new ArgumentException("Слишком много адресатов.");
        Recipients.Add(new(employee, false, employee.Id != current));
    }
    /// <summary>Rechecks list visibility at selection time; adds members without replacing subscribers or personal drafts.</summary>
    public Task AddListAsync(int id) => CanEdit ? Submit(async token =>
    {
        var details = await mailing.GetAsync(id, token); if (details is null) { Status = "Список больше недоступен."; return; }
        if (Recipients.Select(x => x.Id).Union(details.Members.Select(x => x.Id)).Count() > 10000) throw new ArgumentException("Слишком много адресатов.");
        foreach (var employee in details.Members) Add(employee); Status = "Адресаты списка добавлены.";
    }) : active;
    /// <summary>Only manually added rows are removable; subscriber checkboxes can always be cleared.</summary>
    public void Remove(int id) { if (CanEdit && Recipients.FirstOrDefault(x => x.Id == id && !x.Subscriber) is { } row) { Recipients.Remove(row); Changed(); } }
    /// <summary>Legacy check-all explicitly excludes the current operator; manual self-selection remains possible.</summary>
    public void CheckAll(bool selected) { if (CanEdit) { foreach (var row in Recipients) row.Common = selected && row.Id != CurrentEmployeeId; Changed(); } }
    /// <summary>Returns checked common recipients for the separately owned mailing-list creation editor.</summary>
    public IReadOnlyList<MessageEmployee> SelectedEmployees() => Recipients.Where(x => x.Common).Select(x => new MessageEmployee(x.Id, x.Name)).ToArray();
    /// <summary>Captures the complete draft once; validation errors remain editable and never reach any write.</summary>
    public Task SendAsync(bool removeWork)
    {
        if (IsBusy) return active; if (!CanEdit) return Task.CompletedTask;
        if (removeWork && !CanRemoveWork) return Task.CompletedTask;
        var body = CommonText; var recipients = Recipients.Select(x => new MessageRecipientDraft(x.Id, x.Common, CanUsePersonal ? x.PersonalText : "")).ToArray();
        try { MessageSendPlan.Create(documents, body, recipients); }
        catch (ArgumentException) { Status = "Введите непустой текст и выберите адресата; максимум 1000 символов на сообщение."; Changed(); return Task.CompletedTask; }
        return Submit(async token =>
        {
            if (capture is not null && !await selectionAuthority!.AuthorizeAsync(capture, token))
            { Status = "Документы или текущий сотрудник больше недоступны. Ничего не отправлено."; return; }
            RequiresOwnerRefresh = true;
            Result = capture is not null ? await sender.SendAsync(capture, body, recipients, removeWork, token)
                : await sender.SendAsync(source!, documents, body, recipients, removeWork, token);
            RequiresReconciliation = Result.Status != MessageSendStatus.Completed && (Result.Prepared.Count > 0 || Result.Status is MessageSendStatus.Failed or MessageSendStatus.Cancelled or MessageSendStatus.TimedOut);
            Status = Result.Status == MessageSendStatus.Completed ? $"Отправка подтверждена: {Result.Dispatched}." + (removeWork ? " Документы удалены из выбранной работы." : "") :
                Result.Status == MessageSendStatus.Unavailable && Result.Prepared.Count == 0 ? "Документ или один из адресатов больше недоступен. Ничего не отправлено; документы оставлены в работе." :
                $"Отправка не завершена. Создано: {Result.Prepared.Count}; запуск подтверждён: {Result.Dispatched}. Требуется сверка; повтор отключён.";
        });
    }
    /// <summary>Accepts one observed command; duplicates share its completion rather than queueing another mutation.</summary>
    private Task Submit(Func<CancellationToken, Task> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active; IsBusy = true;
        completion = new(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        if (!queue.Writer.TryWrite(action)) throw new InvalidOperationException("Composer queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    /// <summary>Single presentation-context consumer publishes safe outcomes and always completes the accepted caller task.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var action in queue.Reader.ReadAllAsync())
        {
            var accepted = completion!;
            try { await action(lifetime.Token); }
            catch (ArgumentException) { Status = "Проверьте введённые данные и размер списка."; }
            catch (OperationCanceledException) { Status = "Операция отменена."; }
            catch (Exception) { Status = "Не удалось выполнить операцию."; if (RequiresOwnerRefresh) RequiresReconciliation = true; }
            finally { IsBusy = false; Changed(); accepted.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Stops producers, cancels I/O and awaits the only consumer; confirmed send results survive late cancellation.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
