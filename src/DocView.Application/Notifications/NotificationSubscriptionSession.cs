using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Владеет подписками сотрудника и документа и их приёмниками для одного окна приложения.</summary>
/// <remarks>
/// One bounded event queue serializes all database lifecycle calls. Selection, valid packets and the existing
/// client recovery check are producers; there is no second timer. At most twenty-five sockets/receive tasks are owned:
/// one real-operator registration and sixteen distinct main/child/picker source/target registrations. Same document in different
/// view contexts shares only the notification hint, never authorization or viewport state. Eight optional numeric
/// fax-folder subscriptions use the same serialized lifecycle and original condition12 registration contract.
/// The session checks native capability before binding/registering on a real provider; an explicit simulator can
/// supply the same port. New-session insertion happens once; recovery uses idempotent renewal/recreation, preserving
/// the original usage trigger only on insertion. No synchronous UI waits or automatic loops after faults.
/// The owner disposes this session before the refresh controller/readers/logger. Cleanup has a separate five-second
/// deadline per row and is attempted even after an uncertain opening; endpoints remain reserved until that attempt ends.
/// </remarks>
public sealed class NotificationSubscriptionSession : IAsyncDisposable
{
    private readonly INotificationSubscriptionStore store;
    private readonly INotificationReceiverFactory factory;
    private readonly Action<DatabaseNotification> publish;
    private readonly ILogger<NotificationSubscriptionSession> logger;
    private readonly NotificationQueue queue;
    private Registration? employee;
    private readonly Dictionary<int,Registration> documents=[];
    private readonly Dictionary<int,Registration> faxFolders=[];
    private int[] additionalFaxFolders=[];
    private int[] additionalDocuments=[];
    private int selectedDocument, stopped;
    private Task? disposal;
    private string status = "Subscription not started";
    // Protects idempotent disposal ownership; registration fields belong solely to the queue until it has stopped.
    private readonly object disposalGate = new();

    /// <summary>Создаёт бездействующий сеанс; владелец запрашивает начальную сверку после сборки зависимостей и запуска интерфейса.</summary>
    public NotificationSubscriptionSession(INotificationSubscriptionStore store, INotificationReceiverFactory factory,
        Action<DatabaseNotification> publish, ILogger<NotificationSubscriptionSession> logger, ILogger<NotificationQueue> queueLogger)
    {
        this.store = store; this.factory = factory; this.publish = publish; this.logger = logger;
        queue = new NotificationQueue(ReconcileAsync, queueLogger);
    }

    /// <summary>Безопасное диагностическое состояние без адресов, содержимого документов и ошибок SQL.</summary>
    public string Status => Volatile.Read(ref status);

    /// <summary>Ставит восстановление в очередь при запуске, активации или существующей клиентской проверке раз в 60 секунд; в потоке вызова запись не выполняет.</summary>
    public bool RequestReconciliation() => Volatile.Read(ref stopped) == 0 && queue.RequestReconciliation();

    /// <summary>Фиксирует текущую разрешённую карточку единственного документа; null удаляет подписку документа.</summary>
    public void SelectDocument(int? documentId)
    {
        if (documentId <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        if (Volatile.Read(ref stopped) != 0) return;
        int value = documentId ?? 0;
        if (Interlocked.Exchange(ref selectedDocument, value) != value) RequestReconciliation();
    }

    /// <summary>Фиксирует четырнадцать зависимостей дочерних окон и диалогов выбора и не более одной основной опоры; основной выбор остаётся независимым.</summary>
    /// <remarks>UI owner calls after child open/close. One registration per document preserves usage insertion once
    /// while any View remains open. All registration/receiver changes occur on the existing lifecycle queue.</remarks>
    public void SelectAdditionalDocuments(IReadOnlyCollection<int> documentIds)
    {
        if(documentIds.Count>15||documentIds.Any(x=>x<=0))throw new ArgumentException("Invalid owned document set.",nameof(documentIds));
        if(Volatile.Read(ref stopped)!=0)return;
        var next=documentIds.Distinct().Order().ToArray();var previous=Interlocked.Exchange(ref additionalDocuments,next);
        if(!previous.SequenceEqual(next))RequestReconciliation();
    }

    /// <summary>Фиксирует не более восьми принадлежащих владельцу видимых папок факсов; числовое условие 12 остаётся идентификатором папки.</summary>
    public void SelectFaxFolders(IReadOnlyCollection<int> folderIds)
    {
        if (folderIds.Count > 8 || folderIds.Any(id => id <= 0)) throw new ArgumentException("Invalid owned fax folder set.", nameof(folderIds));
        if (Volatile.Read(ref stopped) != 0) return;
        var next = folderIds.Distinct().Order().ToArray(); var previous = Interlocked.Exchange(ref additionalFaxFolders, next);
        if (!previous.SequenceEqual(next)) RequestReconciliation();
    }

    private async Task ReconcileAsync(NotificationBatch _, CancellationToken lifetime)
    {
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime, budget.Token);
        var token = deadline.Token;
        var context = await store.GetContextAsync(token).ConfigureAwait(false);
        if (context is null || !context.HasSender)
        {
            await CloseDocumentsAsync().ConfigureAwait(false);
            await CloseAsync(employee).ConfigureAwait(false); employee = null;
            SetStatus(context is null ? "No unique notification operator" : "Server notification sender unavailable; control reconciliation remains active", true);
            return;
        }
        if (employee is not null && (employee.Request.Parameter != context.EmployeeId || employee.Faulted))
        { await CloseAsync(employee).ConfigureAwait(false); employee = null; }
        employee ??= Create(11, context.EmployeeId);
        if (!await EnsureAsync(employee, token).ConfigureAwait(false))
        {
            await CloseDocumentsAsync().ConfigureAwait(false);
            await CloseAsync(employee).ConfigureAwait(false); employee = null;
            SetStatus("Notification operator is no longer authorized", true); return;
        }
        int selected = Volatile.Read(ref selectedDocument);
        var wanted=Volatile.Read(ref additionalDocuments).Concat(selected>0?[selected]:[]).Distinct().ToHashSet();
        foreach(var id in documents.Keys.Where(x=>!wanted.Contains(x)||documents[x].Faulted).ToArray())
        {var removed=documents[id];documents.Remove(id);await CloseAsync(removed).ConfigureAwait(false);}
        bool denied=false;
        foreach(int id in wanted.Order())
        {
            if(!documents.TryGetValue(id,out var registration)){registration=Create(14,id);documents.Add(id,registration);}
            if(!await EnsureAsync(registration,token).ConfigureAwait(false))
            {documents.Remove(id);await CloseAsync(registration).ConfigureAwait(false);denied=true;}
        }
        var wantedFax = Volatile.Read(ref additionalFaxFolders).ToHashSet();
        foreach (var id in faxFolders.Keys.Where(id => !wantedFax.Contains(id) || faxFolders[id].Faulted).ToArray())
        { var removed = faxFolders[id]; faxFolders.Remove(id); await CloseAsync(removed).ConfigureAwait(false); }
        foreach (int id in wantedFax.Order())
        {
            if (!faxFolders.TryGetValue(id, out var registration)) { registration = Create(12, id); faxFolders.Add(id, registration); }
            if (!await EnsureAsync(registration, token).ConfigureAwait(false))
            { faxFolders.Remove(id); await CloseAsync(registration).ConfigureAwait(false); denied = true; }
        }
        SetStatus(denied?"Some document notification access unavailable":"Notification subscriptions active",denied);
    }

    /// <summary>Очистка под управлением очереди и закрытия удерживает каждую исключительную конечную точку до попытки удалить соответствующую строку.</summary>
    private async Task CloseDocumentsAsync()
    {
        var owned=documents.Values.Concat(faxFolders.Values).ToArray();documents.Clear();faxFolders.Clear();
        foreach(var registration in owned)await CloseAsync(registration).ConfigureAwait(false);
    }

    private Registration Create(int condition, int parameter)
    {
        var receiver = factory.Create();
        var result = new Registration(receiver, new(receiver.Endpoint, condition, parameter));
        result.Running = ReceiveAsync(result);
        return result;
    }

    private async Task ReceiveAsync(Registration registration)
    {
        try
        {
            await registration.Receiver.RunAsync(hint =>
            {
                // Маршрутизация определяется исключительным сокетом, а не недоверенными полями сотрудника в пакете: замещение может упоминать других сотрудников.
                bool expected = registration.Request.Condition == 12
                    ? hint.Kind == DatabaseNotificationKind.Fax && hint.FolderId == registration.Request.Parameter
                    : registration.Request.Condition == 14
                    ? hint.Kind == DatabaseNotificationKind.Document && hint.DocumentId == registration.Request.Parameter
                    : hint.Kind is DatabaseNotificationKind.WorkRefresh or DatabaseNotificationKind.NewMessage
                        or DatabaseNotificationKind.ReadState or DatabaseNotificationKind.WorkPlacement or DatabaseNotificationKind.FolderStructure;
                if (!expected || Volatile.Read(ref stopped) != 0 || registration.Stop.IsCancellationRequested) return;
                RequestReconciliation(); publish(hint);
            }, registration.Stop.Token).ConfigureAwait(false);
            if (!registration.Stop.IsCancellationRequested) registration.Faulted = true;
        }
        catch (OperationCanceledException) when (registration.Stop.IsCancellationRequested) { }
        catch (Exception error)
        {
            registration.Faulted = true;
            logger.LogWarning("Notification receive stopped ({ErrorType}); next recovery event will rebind", error.GetType().Name);
        }
    }

    private Task<bool> EnsureAsync(Registration registration, CancellationToken token)
    {
        bool opening = !registration.Attempted;
        // Отмечаем до ожидания: неизвестный исход записи восстанавливается продлением, а не вторым принудительным INSERT или увеличением использования.
        registration.Attempted = true;
        return store.EnsureAsync(registration.Request, opening, token);
    }

    private async Task CloseAsync(Registration? registration)
    {
        if (registration is null) return;
        await registration.Stop.CancelAsync().ConfigureAwait(false);
        try
        {
            if (registration.Running is not null) await registration.Running.ConfigureAwait(false);
            using var cleanup = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(5));
            await store.RemoveAsync(registration.Request, cleanup.Token).ConfigureAwait(false);
        }
        catch (Exception error) { logger.LogWarning("Notification cleanup not confirmed ({ErrorType}); server trust expiry remains the fallback", error.GetType().Name); }
        finally
        {
            try { await registration.Receiver.DisposeAsync().ConfigureAwait(false); }
            catch (Exception error) { logger.LogWarning("Notification socket cleanup failed ({ErrorType})", error.GetType().Name); }
            registration.Stop.Dispose();
        }
    }

    private void SetStatus(string value, bool degraded = false)
    {
        if (Status == value) return;
        Volatile.Write(ref status, value);
        if (degraded) logger.LogWarning("Notification session: {Status}", value);
        else logger.LogInformation("Notification session: {Status}", value);
    }

    /// <summary>Останавливает отправителей, дожидается операций жизненного цикла и удаляет все ограниченные строки документов и оператора до освобождения сокетов.</summary>
    public ValueTask DisposeAsync() { lock (disposalGate) return new(disposal ??= DisposeCoreAsync()); }
    private async Task DisposeCoreAsync()
    {
        Interlocked.Exchange(ref stopped, 1);
        try { await queue.DisposeAsync().ConfigureAwait(false); }
        finally { await CloseDocumentsAsync().ConfigureAwait(false); await CloseAsync(employee).ConfigureAwait(false); employee = null; }
    }

    private sealed class Registration(INotificationReceiver receiver, NotificationSubscription request)
    {
        internal INotificationReceiver Receiver { get; } = receiver;
        internal NotificationSubscription Request { get; } = request;
        internal CancellationTokenSource Stop { get; } = new();
        internal Task? Running;
        internal bool Attempted;
        internal volatile bool Faulted;
    }
}
