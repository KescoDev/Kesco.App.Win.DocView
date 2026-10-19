using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Presentation-context owner for one finite feature action; passive WPF views never run business I/O.</summary>
/// <remarks>No framework API, polling or background queue. Repeat buttons share the active task; capture occurs
/// before awaiting. Close cancels and drains. Error/status text is a closed vocabulary, never dependency content.</remarks>
public abstract class OwnedFeatureViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task active = Task.CompletedTask;
    private bool closed;
    /// <summary>Disables conflicting draft/selection edits while a captured operation is active.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Safe, content-free user status for the last observed action.</summary>
    public string Status { get; protected set; } = "";
    /// <summary>Last actual external receipt, including unknown; never inferred from a closed window.</summary>
    public DeliveryReceipt? Receipt { get; protected set; }
    /// <summary>Raised on the presentation context for passive bindings.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Observes one captured asynchronous action on the presentation context, with finite cancellation.</summary>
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
    /// <summary>Requests cancellation; receipt semantics remain owned by the workflow, not a button click.</summary>
    public void Cancel() => current?.Cancel();
    /// <summary>Notifies passive views after an atomic presentation state update.</summary>
    protected void Changed()
    { try { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); } catch { /* A passive observer cannot lose operation/close completion. */ } }
    /// <summary>Displays only safe result categories; Accepted has a feature-specific label.</summary>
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
    /// <summary>Closes admission and awaits the active operation before the view releases its owning workflow.</summary>
    public virtual async ValueTask DisposeAsync()
    { if (closed) { await active; return; } closed = true; lifetime.Cancel(); await active; lifetime.Dispose(); }
}
