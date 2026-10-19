using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Владелец MVVM состояния списка, редактора и применения правил и их единственной очереди асинхронных команд.</summary>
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
    /// <summary>Зафиксированные идентификаторы владельца и папки; переход в другое место не перенаправляет этот процесс.</summary>
    public WorkFolderKey Destination { get; } = destination;
    /// <summary>Исходная подпись для узнаваемых заголовков окон; никогда не используется как идентификатор.</summary>
    public string Caption { get; } = caption;
    /// <summary>Одна виртуализированная страница списка; полное чтение таблицы не выполняется, визуальные объекты не удерживаются.</summary>
    public IReadOnlyList<FolderRuleSnapshot> Items { get; private set; } = [];
    /// <summary>Текущее смещение страницы правил.</summary>
    public int Offset { get; private set; }
    /// <summary>Проверка следующей страницы указывает её наличие.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Одна команда очереди владеет состоянием.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Неподтверждённая запись блокирует новые изменения до явного успешного чтения списка.</summary>
    public bool IsUncertain { get; private set; }
    /// <summary>Безопасное описание состояния или ошибки с возможным действием для владеющего View.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Текущий отдельный редактор или null после подтверждённого сохранения либо отмены.</summary>
    public FolderRuleEditDraft? Editor { get; private set; }
    /// <summary>Полная версия правила, зафиксированная при открытии окна области.</summary>
    public FolderRuleSnapshot? Applying { get; private set; }
    /// <summary>Разрешённые варианты области того же владельца, загружаемые только при открытии диалога применения.</summary>
    public IReadOnlyList<FolderDestination> Sources { get; private set; } = [];
    /// <summary>Последний предварительный результат, делающийся недействительным при каждом изменении области.</summary>
    public FolderRulePreview? Preview { get; private set; }
    /// <summary>Монотонная отметка подтверждённого сохранения, сохраняемая даже при ошибке последующего чтения страницы.</summary>
    public long SavedVersion { get; private set; }
    /// <summary>Монотонная отметка завершения, включая явное серверное подтверждение без точных переходов отмены.</summary>
    public long AppliedVersion { get; private set; }
    /// <summary>Основная рабочая область должна обновиться после подтверждённой или неопределённой записи принадлежности.</summary>
    public bool NeedsWorkspaceRefresh { get; private set; }
    /// <summary>Отслеживается владеющими представлениями списка, редактора и области в том же контексте.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Явное повторное чтение также согласует неопределённую запись правила; неудачное чтение не снимает неопределённость.</summary>
    public Task LoadAsync(int offset = 0) => Enqueue(false, async token =>
    {
        var page = await service.ReadAsync(Destination, new(offset), token);
        if (page is null) { Items = []; HasMore = false; Status = "Папка недоступна. Закройте окно и обновите дерево."; return; }
        Items = page.Items; Offset = offset; HasMore = page.HasMore; IsUncertain = false;
        Status = $"Правил на странице: {Items.Count}.";
    });
    /// <summary>Создаёт один черновик из текущего видимого правила без изменения хранилища.</summary>
    public FolderRuleEditDraft BeginEdit(FolderRuleSnapshot? rule = null)
    {
        RequireIdle(); if (Editor is not null || Applying is not null) throw new InvalidOperationException("A child workflow is open.");
        if (rule is not null && !Items.Any(x => ReferenceEquals(x, rule))) throw new ArgumentException("Rule is not in the current page.");
        Editor = new(rule); Status = ""; Changed(); return Editor;
    }
    /// <summary>Отбрасывает только соответствующий отдельный черновик после завершения принятой для него команды.</summary>
    public void CancelEdit(FolderRuleEditDraft draft) { if (!IsBusy && ReferenceEquals(Editor, draft)) { Editor = null; Changed(); } }
    /// <summary>Фиксирует намерение интерфейса до постановки в очередь; само сохранение не меняет размещения заданий.</summary>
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
    /// <summary>Фиксирует подтверждённый выбор; частичное удаление источников блокирует записи до явной повторной загрузки.</summary>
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
    /// <summary>Фиксирует правило, затем загружает достоверное исходное дерево того же владельца для диалога применения.</summary>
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
    /// <summary>Каждое изменение области делает прежний предварительный результат недействительным; он не может разрешить другое применение.</summary>
    public void InvalidatePreview() { previewed = null; Preview = null; Changed(); }
    /// <summary>Предварительный просмотр не меняет задания или историю.</summary>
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
    /// <summary>Указывает, успешно ли просмотрена точная область и можно ли её явно применить.</summary>
    public bool CanApply(WorkFolderKey source, bool includeSubfolders) => !IsBusy && !IsUncertain && previewed is { } p && p.Source == source && p.IncludeSubfolders == includeSubfolders;
    /// <summary>Повторно вычисляет один раз и записывает фактическую историю до любого внешнего обновления рабочей области.</summary>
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
    /// <summary>Закрывает сеанс области только после завершения принятого просмотра или записи.</summary>
    public void CancelApply() { if (!IsBusy) { Applying = null; Sources = []; InvalidatePreview(); } }
    /// <summary>Наблюдаемая отмена каждой команды, включая закрытие дочернего окна во время медленного вызова зависимости.</summary>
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
    /// <summary>Безопасные преобразованные результаты сохраняют черновики для разрешения конфликтов и никогда не расширяют правило незаметно.</summary>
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
    /// <summary>Завершает производителей, отменяет активный ввод-вывод и ожидает потребителя до освобождения источника отмены.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
    private sealed record Job(bool Write, Func<CancellationToken, Task> Action, TaskCompletionSource Done);
}
