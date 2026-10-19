using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Редактируемая строка получателя; подписчика нельзя удалить, а личный текст не зависит от общего выбора.</summary>
public sealed class MessageRecipientRow(MessageEmployee employee, bool subscriber, bool selected) : INotifyPropertyChanged
{
    private bool common = selected; private string personal = "";
    /// <summary>Постоянный идентификатор сотрудника для проверки при итоговой транзакции.</summary>
    public int Id => employee.Id;
    /// <summary>Локализованное имя в списке получателей; никогда не используется для проверки полномочий.</summary>
    public string Name => employee.Name;
    /// <summary>Исходные строки подписчиков документа остаются видимыми и при снятых флажках.</summary>
    public bool Subscriber => subscriber;
    /// <summary>Получает ли сотрудник общее сообщение; оператор может явно выбрать себя.</summary>
    public bool Common { get => common; set { common = value; PropertyChanged?.Invoke(this, new(nameof(Common))); } }
    /// <summary>Личный черновик, доступный только при составлении сообщения по одному документу.</summary>
    public string PersonalText { get => personal; set { personal = value; PropertyChanged?.Invoke(this, new(nameof(PersonalText))); } }
    /// <summary>Наблюдается программными привязками WPF.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Контроллер MVVM одного зафиксированного диалога отправки, выбора получателей, списков и одной попытки отправки.</summary>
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
    /// <summary>Фиксирует локальную настройку оператора для одного документа перед открытием черновика.</summary>
    public void ConfigurePersonalMessages(bool enabled)
    { if (consumer is not null || disposed) throw new InvalidOperationException("MessageDraftAlreadyStarted"); personalMessagesEnabled = enabled; }
    private readonly MessageComposeService compose; private readonly MessageSendService sender; private readonly MailingListService mailing;
    private readonly Channel<Func<CancellationToken, Task>> queue = Channel.CreateBounded<Func<CancellationToken, Task>>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource lifetime = new(); private Task? consumer, disposal; private Task active = Task.CompletedTask;
    private TaskCompletionSource? completion; private bool disposed;
    /// <summary>Фиксирует контекст до того, как навигация изменит назначение отправки или удаления.</summary>
    public MessageSendViewModel(WorkFolderKey source, IReadOnlyList<int> documents, MessageComposeService compose, MessageSendService sender, MailingListService mailing)
    { this.source = source; this.documents = documents.ToArray(); this.compose = compose; this.sender = sender; this.mailing = mailing; }
    /// <summary>Фиксирует выбор независимо от источника и фактические полномочия чтения и действующего лица.</summary>
    public MessageSendViewModel(CapturedMessageDocumentSelection capture, MessageDocumentSelectionController authority,
        MessageComposeService compose, MessageSendService sender, MailingListService mailing,
        Func<IReadOnlyList<int>, CancellationToken, Task<IReadOnlyList<LookupEntry>>>? launchEmployees = null)
    {
        this.capture = capture; selectionAuthority = authority; source = capture.RemovalSource;
        documents = capture.DocumentIds.ToArray(); this.compose = compose; this.sender = sender; this.mailing = mailing; this.launchEmployees = launchEmployees;
    }
    /// <summary>Настраивает проверенный начальный черновик перед загрузкой; не отправляет его и не добавляет вымышленных сотрудников.</summary>
    public void ConfigureLaunchDraft(ComposeMessageLaunch request)
    {
        request.Validate();
        if (disposed || consumer is not null || launchDraft is not null || documents.Length != 1 || documents[0] != request.DocumentId)
            throw new LegacyLaunchException("LaunchMessageDraftInvalid");
        if (!request.EmployeeIds.IsEmpty && launchEmployees is null) throw new LegacyLaunchException("LaunchMessageEmployeeAdapterUnavailable");
        launchDraft = request; CommonText = request.Message;
    }
    /// <summary>Удаление относится только к фактически зафиксированному источнику Work.</summary>
    public bool CanRemoveWork => source is not null;
    /// <summary>Наблюдаемые строки черновика; создаются только загрузкой поставщика и явными командами выбора.</summary>
    public ObservableCollection<MessageRecipientRow> Recipients { get; } = [];
    /// <summary>Простой текст черновика; нормализацией и проверкой управляет сценарий отправки.</summary>
    public string CommonText { get; set; } = "";
    /// <summary>Реальный текущий оператор, независимый от подставленного владельца рабочей папки.</summary>
    public int CurrentEmployeeId { get; private set; }
    /// <summary>Исходная система разрешает личные сообщения только для одного выбранного документа.</summary>
    public bool CanUsePersonal => documents.Length == 1 && personalMessagesEnabled;
    /// <summary>Зафиксированная настройка текущего оператора для архива после подтверждённой отправки без удаления.</summary>
    public bool GoToNext { get; private set; } = true;
    /// <summary>Одна принятая команда владеет состоянием и вводом интерфейса.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Неизвестная или частичная запись требует сверки; у этого черновика нет кнопки повторной отправки.</summary>
    public bool RequiresReconciliation { get; private set; }
    /// <summary>Архив владельца обновляется после любой попытки отправки, включая неизвестный исход.</summary>
    public bool RequiresOwnerRefresh { get; private set; }
    /// <summary>Последний полный или частичный результат отправки, сохраняющий идентификаторы без раскрытия исключений базы данных.</summary>
    public MessageSendResult? Result { get; private set; }
    /// <summary>Правка блокируется на время команд и после подтверждённой отправки либо отправки с неизвестным исходом.</summary>
    public bool CanEdit => !disposed && !IsBusy && CurrentEmployeeId > 0 && !RequiresReconciliation && Result?.Status != MessageSendStatus.Completed;
    /// <summary>Безопасное видимое состояние, включая число частично подготовленных и отправленных сообщений.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Текущая ограниченная страница поиска.</summary>
    public IReadOnlyList<MessageEmployee> SearchResults { get; private set; } = [];
    /// <summary>Состояние поиска для явных кнопок перелистывания.</summary>
    public string SearchText { get; private set; } = "";
    /// <summary>Текущее смещение поиска.</summary>
    public int SearchOffset { get; private set; }
    /// <summary>Наличие следующей ограниченной страницы сотрудников.</summary>
    public bool SearchHasMore { get; private set; }
    /// <summary>Текущая ограниченная страница списков; участники загружаются только при явном выборе.</summary>
    public IReadOnlyList<MailingListSummary> Lists { get; private set; } = [];
    /// <summary>Текущее смещение списков рассылки.</summary>
    public int ListOffset { get; private set; }
    /// <summary>Наличие следующей страницы списков рассылки.</summary>
    public bool ListsHaveMore { get; private set; }
    /// <summary>Вызывается в контексте представления; родитель владеет подписками и временем жизни.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Первичный поиск добавляет невыбранных неудаляемых подписчиков без отметки или отправки сообщений.</summary>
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
    /// <summary>Явное событие поиска или перелистывания; без таймера на каждое нажатие и предварительной загрузки всего справочника.</summary>
    public Task SearchAsync(string query, int offset = 0) => CanEdit ? Submit(async token =>
    { var page = await mailing.SearchAsync(query, new(offset), token); SearchText = query; SearchOffset = offset; SearchResults = page.Items; SearchHasMore = page.HasMore; }) : active;
    /// <summary>Загружает следующую страницу списков, не меняя черновик получателей.</summary>
    public Task ListsAsync(int offset) => CanEdit ? Submit(async token =>
    { var page = await mailing.ListAsync(new(offset), false, token); Lists = page.Items; ListOffset = offset; ListsHaveMore = page.HasMore; }) : active;
    /// <summary>Добавляет сотрудника из текущих проверенных результатов; повторный выбор повторно отмечает только общих получателей, кроме самого оператора.</summary>
    public void AddEmployee(int id) { if (CanEdit && SearchResults.FirstOrDefault(x => x.Id == id) is { } employee) { Add(employee); Changed(); } }
    /// <summary>Сохраняет подписку и личное состояние, а повторный выбор другого сотрудника включает общее сообщение, как в исходной системе.</summary>
    private void Add(MessageEmployee employee, int? actor = null)
    {
        int current = actor ?? CurrentEmployeeId;
        var existing = Recipients.FirstOrDefault(x => x.Id == employee.Id);
        if (existing is not null) { if (employee.Id != current) existing.Common = true; return; }
        if (Recipients.Count >= 10000) throw new ArgumentException("Слишком много адресатов.");
        Recipients.Add(new(employee, false, employee.Id != current));
    }
    /// <summary>Повторно проверяет видимость списка при выборе; добавляет участников без замены подписчиков и личных черновиков.</summary>
    public Task AddListAsync(int id) => CanEdit ? Submit(async token =>
    {
        var details = await mailing.GetAsync(id, token); if (details is null) { Status = "Список больше недоступен."; return; }
        if (Recipients.Select(x => x.Id).Union(details.Members.Select(x => x.Id)).Count() > 10000) throw new ArgumentException("Слишком много адресатов.");
        foreach (var employee in details.Members) Add(employee); Status = "Адресаты списка добавлены.";
    }) : active;
    /// <summary>Удаляются только добавленные вручную строки; флажки подписчиков всегда можно снять.</summary>
    public void Remove(int id) { if (CanEdit && Recipients.FirstOrDefault(x => x.Id == id && !x.Subscriber) is { } row) { Recipients.Remove(row); Changed(); } }
    /// <summary>Общий выбор исходной системы исключает текущего оператора; ручной выбор себя остаётся возможным.</summary>
    public void CheckAll(bool selected) { if (CanEdit) { foreach (var row in Recipients) row.Common = selected && row.Id != CurrentEmployeeId; Changed(); } }
    /// <summary>Возвращает отмеченных общих получателей для отдельного редактора создания списка рассылки.</summary>
    public IReadOnlyList<MessageEmployee> SelectedEmployees() => Recipients.Where(x => x.Common).Select(x => new MessageEmployee(x.Id, x.Name)).ToArray();
    /// <summary>Однократно фиксирует весь черновик; ошибки проверки допускают правку и никогда не приводят к записи.</summary>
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
    /// <summary>Принимает одну наблюдаемую команду; повторные вызовы разделяют её завершение, не ставя в очередь новое изменение.</summary>
    private Task Submit(Func<CancellationToken, Task> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active; IsBusy = true;
        completion = new(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        if (!queue.Writer.TryWrite(action)) throw new InvalidOperationException("Composer queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    /// <summary>Единственный обработчик контекста представления публикует безопасные результаты и всегда завершает принятую задачу вызывающего.</summary>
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
    /// <summary>Останавливает источники команд, отменяет ввод-вывод и ожидает единственный обработчик; поздняя отмена не теряет подтверждённые результаты отправки.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
