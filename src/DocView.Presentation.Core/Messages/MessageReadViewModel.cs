using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Владелец MVVM ручных и автоматических отметок сообщений, регистрации общей истории и сверки после записи.</summary>
/// <remarks>UI-context entry points. A capacity-one write queue serializes actions; repeats while busy share the accepted task.
/// A separate latest-selection queue owns at most one cancellable deadline wait and one pending selection.
/// This wait implements legacy ReadTimeout, never periodic polling. Each task/resource has an owning consumer;
/// shutdown cancels waiting/I/O and drains both queues. Confirmed writes enter history before later cancellable work.</remarks>
public sealed partial class MessageReadViewModel(MessageReadService service, WorkHistoryViewModel history,
    Func<Task> reconcile, TimeProvider? timeProvider = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Channel<WriteJob> writes = Channel.CreateBounded<WriteJob>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true });
    private readonly Channel<AutoJob> selections = Channel.CreateBounded<AutoJob>(new BoundedChannelOptions(1) { SingleReader = false, SingleWriter = true });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? waiting;
    private CancellationTokenSource? writeCancellation;
    private Task? writeConsumer, autoConsumer, initialization, disposal;
    private Task active = Task.CompletedTask;
    private long selectionRevision;
    private bool disposed, suspended;
    private MessageReadOptions? options;
    /// <summary>Одна принятая запись и её сверка владеют контроллером; окно блокирует конфликтующие редакторы и историю.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Неизвестный исход записи запрещает новую отметку до явного обновления архива.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Безопасный исход записи или настройки, включая подтверждённый частичный прогресс после отмены или ошибки.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Наблюдается только в контексте представления владельца.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Однократно загружает настройки задержки; ошибка запрещает автоматическую отметку, сохраняя ручные команды.</summary>
    public Task InitializeAsync() => initialization ??= InitializeCoreAsync();
    /// <summary>Управляет загрузкой настроек на время жизни окна; при ошибке поставщика нет запасной записи и скрытого значения по умолчанию.</summary>
    private async Task InitializeCoreAsync()
    {
        long revision = optionsRevision;
        try { var loaded = await service.LoadOptionsAsync(lifetime.Token); if (!disposed && revision == optionsRevision) options = loaded; }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { Status = "Не удалось загрузить настройку автопрочтения. Доступна ручная отметка."; Changed(); }
    }
    /// <summary>Запускает один срок ожидания по реальному времени после разрешённого выбора одного документа; смена выбора отменяет устаревшее ожидание.</summary>
    public void ArmAutomatic(int documentId, bool unread)
    {
        CancelAutomatic();
        if (disposed || suspended || IsBusy || RequiresRefresh || !unread || options is not { DelayMilliseconds: > 0 }) return;
        selections.Writer.TryWrite(new(selectionRevision, documentId, (timeProvider ?? TimeProvider.System).GetUtcNow().AddMilliseconds(options.DelayMilliseconds)));
        autoConsumer ??= ConsumeAutomaticAsync();
    }
    /// <summary>Отменяет ожидающую автоматическую работу, не отменяя уже принятую в очередь изменений запись.</summary>
    public void CancelAutomatic()
    {
        selectionRevision++; waiting?.Cancel();
        while (selections.Reader.TryRead(out _)) { }
    }
    /// <summary>Явная отмена пользователя прекращает ожидание и текущий ввод-вывод; ранее записанные кортежи остаются в истории.</summary>
    public void Cancel() { CancelAutomatic(); writeCancellation?.Cancel(); }
    /// <summary>Окно владельца приостанавливает автоматический вход на время редакторов и истории; возобновление не запускает таймер для неизменённых документов.</summary>
    public void SetSuspended(bool value)
    { if (suspended == value) return; suspended = value; if (value) CancelAutomatic(); }
    /// <summary>Явное успешное обновление архива снимает запрет интерфейса после неизвестного исхода записи; прежняя операция не повторяется.</summary>
    public void Reconciled() { RequiresRefresh = false; Changed(); }
    /// <summary>Фиксирует выбранные идентификаторы и направление; Space вызывает с readOnly=true и никогда не создаёт отметку непрочитанного.</summary>
    public Task MarkAsync(IReadOnlyList<WorkDocument> documents, bool readOnly = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active;
        bool read = documents.Any(d => !d.IsRead);
        if (documents.Count == 0 || RequiresRefresh || suspended || (readOnly && !read)) return Task.CompletedTask;
        return Enqueue(documents.Select(d => d.DocumentId).Distinct().ToArray(), read);
    }
    /// <summary>Штатная отметка базы перед составлением сообщения по зафиксированным идентификаторам без вымышленных строк Work.</summary>
    public Task MarkCapturedIdsAsync(IReadOnlyList<int> documents)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active;
        int[] ids = documents.ToArray();
        if (ids.Length is 0 or > 100 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length) throw new ArgumentException("Invalid message document selection.");
        return RequiresRefresh || suspended ? Task.CompletedTask : Enqueue(ids, true);
    }
    /// <summary>При завершении владелец отменяет единственную принятую отметку перед ожиданием команды подготовки сообщения.</summary>
    public void CancelPendingWrites() { if (!disposed) writeCancellation?.Cancel(); }
    /// <summary>Принимает одно зафиксированное изменение и создаёт отменяемый ресурс; обработчик владеет освобождением и завершением.</summary>
    private Task Enqueue(int[] ids, bool read)
    {
        CancelAutomatic(); IsBusy = true;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); active = completion.Task;
        writeCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        if (!writes.Writer.TryWrite(new(ids, read, completion, writeCancellation))) throw new InvalidOperationException("Message mutation queue invariant violated.");
        writeConsumer ??= ConsumeWritesAsync(); Changed(); return active;
    }
    /// <summary>Последовательно наблюдает записанные кортежи и всегда пытается выполнить сверку только чтением после попытки записи.</summary>
    private async Task ConsumeWritesAsync()
    {
        await foreach (var job in writes.Reader.ReadAllAsync())
        {
            int completed = 0;
            try
            {
                await foreach (var receipt in service.MarkSelectionAsync(job.Ids, job.Read, job.Cancellation.Token))
                { history.RecordRead(receipt); completed++; }
                Status = $"{(job.Read ? "Прочитано" : "Непрочитано")}. Обработано: {completed}.";
            }
            catch (MessageReadBatchException error)
            { RequiresRefresh = true; Status = $"Подтверждено: {completed}; не подтверждено: {error.FailedTuples}. Обновите архив перед новой отметкой."; }
            catch (Exception)
            { RequiresRefresh = true; Status = $"Подтверждено: {completed}. Остальной результат не подтверждён. Обновите архив перед новой отметкой."; }
            finally
            {
                try { if (!disposed) await reconcile(); }
                catch (Exception) { RequiresRefresh = true; Status = "Отметка выполнена или частично выполнена; обновление архива не удалось. Нажмите F5."; }
                writeCancellation = null; job.Cancellation.Dispose(); IsBusy = false; Changed(); job.Completion.TrySetResult();
            }
        }
    }
    /// <summary>Управляет одним ожиданием срока; источники команд отменяют его при смене выбора. Поставить запись в очередь может только всё ещё текущий выбор.</summary>
    private async Task ConsumeAutomaticAsync()
    {
        await foreach (var job in selections.Reader.ReadAllAsync())
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            waiting = cancellation;
            try
            {
                var clock = timeProvider ?? TimeProvider.System; var delay = job.Due - clock.GetUtcNow();
                if (delay > TimeSpan.Zero) await Task.Delay(delay, clock, cancellation.Token);
                waiting = null;
                if (job.Revision == selectionRevision && !disposed && !suspended && !IsBusy && !RequiresRefresh)
                    await Enqueue([job.Document], true);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            finally { waiting = null; }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отменяет автоматический обработчик и обработчик отметок, ожидает их завершения до освобождения общей истории, модели и журналирования.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        disposed = true; CancelAutomatic(); lifetime.Cancel(); selections.Writer.TryComplete(); writes.Writer.TryComplete();
        if (initialization is not null) await initialization;
        if (autoConsumer is not null) await autoConsumer;
        if (writeConsumer is not null) await writeConsumer;
        lifetime.Dispose();
    }
    private sealed record WriteJob(int[] Ids, bool Read, TaskCompletionSource Completion, CancellationTokenSource Cancellation);
    private sealed record AutoJob(long Revision, int Document, DateTimeOffset Due);
}

