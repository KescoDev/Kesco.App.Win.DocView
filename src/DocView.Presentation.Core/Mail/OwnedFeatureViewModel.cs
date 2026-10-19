using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Владелец одного конечного действия функции в контексте представления; пассивные представления WPF не выполняют деловой ввод-вывод.</summary>
/// <remarks>No framework API, polling or background queue. Repeat buttons share the active task; capture occurs
/// before awaiting. Close cancels and drains. Error/status text is a closed vocabulary, never dependency content.</remarks>
public abstract class OwnedFeatureViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task active = Task.CompletedTask;
    private bool closed;
    /// <summary>Отключает конфликтующие правки черновика и выделения на время зафиксированной операции.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Безопасное пользовательское состояние последнего наблюдаемого действия без содержимого.</summary>
    public string Status { get; protected set; } = "";
    /// <summary>Последнее фактическое внешнее подтверждение, включая неизвестность; не выводится из закрытия окна.</summary>
    public DeliveryReceipt? Receipt { get; protected set; }
    /// <summary>Вызывается в контексте представления для пассивных привязок.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Наблюдает одно зафиксированное асинхронное действие в контексте представления с конечной отменой.</summary>
    protected Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (closed) return Task.CompletedTask;
        if (IsBusy) return active;
        IsBusy = true; var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); current = operation;
        operation.CancelAfter(TimeSpan.FromMinutes(2));
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        active = completion.Task;
        Changed();
        _ = ExecuteAsync(); return completion.Task;
        async Task ExecuteAsync()
        {
            try { await action(operation.Token); }
            catch (OperationCanceledException) { Status = "Операция отменена."; }
            catch (DeliveryRefusalException refusal) { Status = SafeIssue(refusal.Issue); }
            catch { Status = "Операция недоступна."; }
            finally
            {
                operation.Dispose(); current = null; IsBusy = false; completion.TrySetResult(); Changed();
            }
        }
    }
    /// <summary>Запрашивает отмену; смысл подтверждения определяется процессом, а не щелчком кнопки.</summary>
    public void Cancel() => current?.Cancel();
    /// <summary>Уведомляет пассивные представления после атомарного обновления состояния представления.</summary>
    protected void Changed()
    { try { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); } catch { /* Пассивный наблюдатель не может потерять завершение операции или закрытия. */ } }
    /// <summary>Показывает только безопасные категории результата; Accepted имеет название, зависящее от функции.</summary>
    protected void Display(DeliveryReceipt value, string accepted)
    {
        Receipt = value;
        Status = value.State == DeliveryState.Accepted ? accepted : value.State == DeliveryState.Unknown
            ? "Исход неизвестен. Выполните проверку состояния; повтор автоматически не выполняется." : SafeIssue(value.Issue);
        if (value.Issue == DeliveryIssue.CleanupFailed) Status += " Освобождение ресурсов требует проверки.";
    }
    private static string SafeIssue(DeliveryIssue issue) => issue switch
    {
        DeliveryIssue.Denied => "Нет права на выбранное действие.",
        DeliveryIssue.Invalid => "Проверьте заполнение и выбранные файлы.",
        DeliveryIssue.SourceChanged => "Источник изменился. Обновите список.",
        DeliveryIssue.Busy => "Источник занят. Повторите после завершения записи.",
        DeliveryIssue.Cancelled => "Операция отменена.",
        DeliveryIssue.TimedOut => "Истёк срок ожидания.",
        DeliveryIssue.Capacity => "Превышен размер допустимого набора.",
        _ => "Действие не выполнено. Проверьте доступность источника."
    };
    /// <summary>Закрывает допуск и ожидает активную операцию до освобождения представлением своего процесса.</summary>
    public virtual async ValueTask DisposeAsync()
    { if (closed) { await active; return; } closed = true; lifetime.Cancel(); await active; lifetime.Dispose(); }
}
