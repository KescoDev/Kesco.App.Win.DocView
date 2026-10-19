using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Зафиксированное действие принадлежащего модели редактора рассылки; для удаления есть отдельное представление подтверждения.</summary>
public enum MailingListEditMode
{
    /// <summary>Ни черновик, ни подтверждение не открыты.</summary>
    None,
    /// <summary>Создаёт список, принадлежащий текущему оператору.</summary>
    Create,
    /// <summary>Заменяет имя и участников, сохраняя права общего доступа.</summary>
    Members,
    /// <summary>Заменяет права общего доступа, сохраняя имя и участников.</summary>
    Sharing,
    /// <summary>Запрашивает явное положительное подтверждение удаления.</summary>
    Delete
}

/// <summary>Владелец MVVM диспетчера списков, выбора сотрудников и одного дочернего процесса редактирования или подтверждения.</summary>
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
    /// <summary>Ограниченная страница диспетчера, заменяемая только после наблюдаемого результата поставщика.</summary>
    public IReadOnlyList<MailingListSummary> Lists { get; private set; } = [];
    /// <summary>Сведения выбранного списка; просмотр общего списка не даёт прав редактирования.</summary>
    public MailingListDetails? Details { get; private set; }
    /// <summary>Явное состояние редактора, независимое от времени жизни окна WPF.</summary>
    public MailingListEditMode Mode { get; private set; }
    /// <summary>Ненормализованный черновик изменений, сохраняемый после ошибок проверки или поставщика.</summary>
    public string Name { get; set; } = "";
    /// <summary>Участники черновика или получатели общего доступа; набор меняется только явными добавлением и удалением.</summary>
    public ObservableCollection<MessageEmployee> Employees { get; } = [];
    /// <summary>Ограниченный результат выбора сотрудников, никогда не весь справочник.</summary>
    public IReadOnlyList<MessageEmployee> SearchResults { get; private set; } = [];
    /// <summary>Зафиксированное поисковое выражение отображаемой страницы.</summary>
    public string SearchText { get; private set; } = "";
    /// <summary>Смещение страницы диспетчера в постоянном порядке поставщика.</summary>
    public int Offset { get; private set; }
    /// <summary>Смещение страницы поиска в постоянном порядке поставщика.</summary>
    public int SearchOffset { get; private set; }
    /// <summary>Указывает наличие следующей страницы диспетчера.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Указывает наличие следующей страницы сотрудников.</summary>
    public bool SearchHasMore { get; private set; }
    /// <summary>Текущий порядок диспетчера; подтверждённая настройка сохраняется отдельно.</summary>
    public bool SortByAuthor { get; private set; } = sortByAuthor;
    /// <summary>Новый отдельный диспетчер принимает подтверждённый порядок; открытые редакторы остаются независимыми.</summary>
    public void ConfigureInitialSort(bool value)
    { if (consumer is not null || disposed) throw new InvalidOperationException("MailingManagerAlreadyStarted"); SortByAuthor = value; }
    /// <summary>Одна принятая операция владеет изменяемым состоянием; повторные команды используют её задачу.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Неизвестный результат записи запрещает следующее изменение до явного успешного обновления диспетчера.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Подтверждённый результат сохраняется при поздней отмене и сообщает представлению о возможности закрыть дочерний редактор.</summary>
    public bool LastWriteSucceeded { get; private set; }
    /// <summary>Безопасный текст состояния и ошибок; никогда не содержит SQL, учётных данных или текста исключения поставщика.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Вызывается в контексте представления владельца для пассивных представлений.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Обновляет видимые списки, очищает устаревшие сведения и снимает запрет из-за неопределённой записи, не повторяя запись.</summary>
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
    /// <summary>Загружает выбранный список по требованию; диспетчер запрещает дальнейший выбор до завершения этой задачи.</summary>
    public Task SelectAsync(int id)
    {
        if (Mode != MailingListEditMode.None) return Task.CompletedTask;
        return Submit(async token => { Details = null; Details = await service.GetAsync(id, token); Status = Details is null ? "Список больше недоступен." : $"Участников: {Details.Members.Count}."; });
    }
    /// <summary>Начинает пустой локальный черновик без записи; составитель может передать явно выбранных получателей.</summary>
    public void BeginCreate(IEnumerable<MessageEmployee>? initial = null)
    {
        if (!CanBegin()) return; capturedId = null; Name = ""; SetEmployees(initial ?? []); Mode = MailingListEditMode.Create; ResetEditor(); Changed();
    }
    /// <summary>Повторно проверяет видимость и права владельца до фиксации контекста редактирования, общего доступа или удаления.</summary>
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
    /// <summary>Ищет только при явном запросе или переходе страницы, используя ту же последовательную очередь, что и редактор.</summary>
    public Task SearchAsync(string query, int offset = 0)
    {
        if (Mode is MailingListEditMode.None or MailingListEditMode.Delete) return Task.CompletedTask;
        var page = new PageRequest(offset);
        return Submit(async token =>
        { var result = await service.SearchAsync(query, page, token); token.ThrowIfCancellationRequested(); SearchText = query; SearchOffset = offset; SearchResults = result.Items; SearchHasMore = result.HasMore; });
    }
    /// <summary>Однократно добавляет выбранного сотрудника справочника, сохраняя участников, отсутствующих в текущем отфильтрованном справочнике.</summary>
    public void AddEmployee(MessageEmployee employee)
    {
        if (disposed || IsBusy || Mode is MailingListEditMode.None or MailingListEditMode.Delete) return;
        if (!SearchResults.Any(x => x.Id == employee.Id) || Employees.Any(x => x.Id == employee.Id)) return;
        Employees.Add(employee); Changed();
    }
    /// <summary>Удаляет получателей черновика только после явного подтверждения дочернего представления; записи в базу данных нет.</summary>
    public void RemoveEmployees(IEnumerable<int> ids, bool confirmed)
    {
        if (!confirmed || disposed || IsBusy || Mode is MailingListEditMode.None or MailingListEditMode.Delete) return;
        var selected = ids.ToHashSet(); foreach (var employee in Employees.Where(x => selected.Contains(x.Id)).ToArray()) Employees.Remove(employee); Changed();
    }
    /// <summary>Однократно отправляет зафиксированный черновик; удаление требует отдельного явного положительного подтверждения.</summary>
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
            // Подтверждение сохраняется до обновления, чувствительного к отмене; закрытие редактора не выполняет вторую запись.
            LastWriteSucceeded = saved; Status = saved ? "Изменения сохранены." : "Список недоступен или право владельца утрачено. Обновите список.";
            if (!saved) RequiresRefresh = true;
        }, true);
    }
    /// <summary>Отменяет незавершённую задачу редактора и наблюдает её завершение до освобождения зафиксированного черновика.</summary>
    public async Task CloseEditorAsync()
    {
        current?.Cancel(); await active; Mode = MailingListEditMode.None; capturedId = null; Employees.Clear(); SearchResults = []; Changed();
    }
    /// <summary>Явная отмена никогда не повторяет и не отбрасывает подтверждённое сохранение.</summary>
    public void Cancel() => current?.Cancel();
    private bool CanBegin() => !disposed && !IsBusy && !RequiresRefresh && Mode == MailingListEditMode.None;
    private void ResetEditor() { Status = ""; LastWriteSucceeded = false; SearchResults = []; SearchText = ""; SearchOffset = 0; SearchHasMore = false; }
    private void SetEmployees(IEnumerable<MessageEmployee> employees)
    { Employees.Clear(); foreach (var employee in employees.DistinctBy(x => x.Id)) Employees.Add(employee); }
    /// <summary>Принимает одну наблюдаемую задачу; её потребитель отвечает за освобождение отмены, ошибки и уведомления состояния.</summary>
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
    /// <summary>Останавливает производителей, отменяет активный ввод-вывод и ожидает единственного потребителя до освобождения родительского окна.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
    private sealed record Job(Func<CancellationToken, Task> Action, bool Write, CancellationTokenSource Cancellation, TaskCompletionSource Completion);
}
