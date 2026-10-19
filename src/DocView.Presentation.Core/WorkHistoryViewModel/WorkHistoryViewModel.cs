using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Владеет событийной очередью отмены и повтора главного окна и историей Application; используется его редакторами работы с документом.</summary>
/// <remarks>Capacity 1, one consumer started on the first UI command to capture its presentation context.
/// Registrations are synchronous UI events after confirmed writes; owner forbids other editors during replay.
/// Duplicate commands share one task. Close completes producer, cancels I/O and drains accepted work, without timers.</remarks>
public sealed partial class WorkHistoryViewModel(WorkHistory history, ILogger<WorkHistoryViewModel>? logger = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource lifetime = new();
    private Task? consumer, disposal;
    private Task active = Task.CompletedTask;
    private bool disposed;
    /// <summary>Запрещает перекрывающиеся правки и команды воспроизведения, пока элемент очереди владеет историей.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Неизвестный исход записи блокирует воспроизведение до явной очистки истории; автоматического повтора нет.</summary>
    public bool IsUncertain { get; private set; }
    /// <summary>Безопасный видимый результат отдельно от состояния навигации архива.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Записи действий от новых к старым для выбора в меню.</summary>
    public IReadOnlyList<ArchiveHistoryEntry> Undo => history.Undo;
    /// <summary>Записи повтора от новых к старым; новое фактическое изменение их очищает.</summary>
    public IReadOnlyList<ArchiveHistoryEntry> Redo => history.Redo;
    /// <summary>Может ли одна команда отмены войти в очередь.</summary>
    public bool CanUndo => !disposed && !IsBusy && !IsUncertain && Undo.Count > 0;
    /// <summary>Может ли одна команда повтора войти в очередь.</summary>
    public bool CanRedo => !disposed && !IsBusy && !IsUncertain && Redo.Count > 0;
    /// <summary>Наблюдается MainWindow в его контексте представления.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Вызывается контроллером одного документа сразу после подтверждённого добавления, до отменяемых последующих чтений.</summary>
    public void RecordAdded(WorkPlacementReceipt receipt) { EnsureRegistration(); history.RecordAdded(receipt); Changed(); }
    /// <summary>Вызывается пакетным контроллером после записи с каждым фактическим переходом, зафиксированным поставщиком.</summary>
    public void RecordBatch(WorkBatchReceipt receipt) { EnsureRegistration(); history.RecordBatch(receipt); Changed(); }
    /// <summary>Фиксирует подтверждённое общее действие без превращения владельца в обычного рабочего субъекта полномочий.</summary>
    public void RecordShared(SharedFolderKey folder, WorkBatchReceipt receipt) { EnsureRegistration(); history.RecordShared(folder, receipt); Changed(); }
    /// <summary>Регистрирует подтверждённый кортеж явной или автоматической отметки сообщения до начала следующей отменяемой операции.</summary>
    public void RecordRead(MessageReadReceipt receipt) { EnsureRegistration(); history.RecordRead(receipt); Changed(); }
    /// <summary>Регистрирует атомарную запись свойств и лиц до отменяемой перезагрузки или завершения владельца.</summary>
    public void RecordProperties(DocumentReadContext context, DocumentPropertySnapshot before, DocumentPropertyWrite receipt)
    { EnsureRegistration(); history.RecordProperties(context, before, receipt); Changed(); }
    /// <summary>Немедленно регистрирует подтверждение подписи; небезопасная отмена финансовой или чужой подписи всё равно сбрасывает повтор.</summary>
    public void RecordSignature(DocumentSignatureSnapshot before, DocumentSignatureReceipt receipt, bool added)
    { EnsureRegistration(); history.RecordSignature(before, receipt, added); Changed(); }
    private void EnsureRegistration() { ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) throw new InvalidOperationException("History replay owns state."); }
    /// <summary>Ставит отмену или повтор одной либо нескольких записей в очередь; не использует таймер для обнаружения завершения команды.</summary>
    public Task ReplayAsync(bool forward, int count = 1)
    {
        ObjectDisposedException.ThrowIf(disposed, this); if (IsBusy) return active;
        if (!(forward ? CanRedo : CanUndo)) return Task.CompletedTask;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count); if (count > WorkHistory.Capacity) throw new ArgumentOutOfRangeException(nameof(count));
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        active = completion.Task; IsBusy = true;
        if (!queue.Writer.TryWrite(new(forward, count, completion))) throw new InvalidOperationException("History queue invariant violated.");
        consumer ??= ConsumeAsync(); Changed(); return active;
    }
    /// <summary>Явное восстановление очищает только память; не пытается обратить возможную уже записанную операцию базы.</summary>
    public void Clear() { EnsureRegistration(); history.Clear(); IsUncertain = false; Status = "История очищена. Данные не изменены."; Changed(); }
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            try
            {
                int completed = await history.ReplayAsync(job.Forward, job.Count, lifetime.Token);
                Status = completed == job.Count ? $"{(job.Forward ? "Повторено" : "Отменено")}: {completed}."
                    : $"Выполнено: {completed}. Документ или папка недоступны; история оставшихся действий сохранена.";
            }
            catch (Exception)
            { IsUncertain = true; Status = "Результат истории не подтверждён. Обновите данные и очистите историю перед новыми отменами."; }
            finally { IsBusy = false; Changed(); job.Completion.TrySetResult(); }
        }
    }
    private void Changed()
    {
        try { PropertyChanged?.Invoke(this, new(null)); }
        catch (Exception error)
        {
            Status = "Не удалось обновить отображение истории.";
            try { logger?.LogWarning(error, "History view notification failed"); } catch { /* Ошибка наблюдателя или приёмника не может оставить задачу очереди или аренду без владельца. */ }
        }
    }
    /// <summary>Ожидает единственный обработчик до освобождения журналов и состояния представления главным окном.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; if (documentCompletion is not null) await documentCompletion.Task; lifetime.Dispose(); }
    private sealed record Job(bool Forward, int Count, TaskCompletionSource Completion);
}
