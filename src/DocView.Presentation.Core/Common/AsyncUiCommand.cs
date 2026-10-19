using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимая однократно исполняемая команда MVVM с наблюдаемой ошибкой и собственным асинхронным временем жизни.</summary>
/// <remarks>Created by a ViewModel and invoked on its presentation context. ICommand is the BCL contract
/// shared by WPF and Avalonia; no CommandManager/Dispatcher is used. A repeated invocation joins the current
/// task instead of issuing a second write. The owner invalidates CanExecute when its state changes, cancels
/// on shutdown, and awaits DisposeAsync before disposing dependencies. Cancellation is cooperative; it never
/// claims that a possibly committed write has been rolled back. Execution errors are observed/logged here.</remarks>
public sealed class AsyncUiCommand : ICommand, INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Func<object?, CancellationToken, Task> execute;
    private readonly Predicate<object?> canExecute;
    private readonly ILogger logger;
    private readonly Action? failed;
    private readonly CancellationTokenSource lifetime = new();
    private Task active = Task.CompletedTask;
    private Task runner = Task.CompletedTask;
    private Task? disposal;
    private bool stopping;
    /// <summary>Создаёт команду; обработчик ошибки может обновить состояние владельца, но не должен повторять действие.</summary>
    public AsyncUiCommand(Func<object?, CancellationToken, Task> execute, ILogger logger,
        Predicate<object?>? canExecute = null, Action? failed = null)
    {
        this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.canExecute = canExecute ?? (_ => true); this.failed = failed;
    }
    /// <summary>Истина от принятия намерения до наблюдаемого завершения; повторный ввод не перекрывает это действие.</summary>
    public bool IsRunning { get; private set; }
    /// <summary>Безопасный общий текст ошибки; исходные исключения и содержимое документа не становятся текстом привязки интерфейса.</summary>
    public string Error { get; private set; } = "";
    /// <summary>Собственная наблюдаемая задача, включая выполнение через ICommand.Execute.</summary>
    public Task ExecutionTask => active;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;
    /// <inheritdoc />
    public bool CanExecute(object? parameter) => !stopping && !IsRunning && canExecute(parameter);
    /// <summary>Входная точка среды; ошибки отражаются в Error и журнале без ненаблюдаемого исключения async-void.</summary>
    public void Execute(object? parameter) => ExecuteAsync(parameter);
    /// <summary>Вход для работы без интерфейса и тестов; недоступное намерение ничего не делает, повторное ожидает текущее выполнение.</summary>
    public Task ExecuteAsync(object? parameter = null)
    {
        if (IsRunning) return active;
        if (!CanExecute(parameter)) return Task.CompletedTask;
        // Устанавливаем владение до того, как синхронное уведомление состояния сможет запросить завершение или повторно войти в Execute.
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        active = completion.Task; IsRunning = true; Error = "";
        runner = RunCoreAsync(parameter, completion);
        return active;
    }
    private async Task RunCoreAsync(object? parameter, TaskCompletionSource completion)
    {
        var elapsed = Stopwatch.StartNew(); IDisposable? scope = null; string outcome = "Completed";
        try { scope = logger.BeginScope(new Dictionary<string, object?> { { "OperationId", Guid.NewGuid() }, { "Operation", "UiCommand" } }); logger.LogDebug("UI command started"); } catch {/* Ошибка приёмника не должна препятствовать действию пользователя. */}
        try
        {
            Changed(); await execute(parameter, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { outcome = "Cancelled"; }
        catch (Exception error)
        {
            Error = "Не удалось выполнить действие. Подробности сохранены в журнале.";
            outcome = "Failed";
            try { logger.LogError(error, "MVVM command failed: {ExceptionType}", error.GetType().Name); }
            catch { /* Диагностика не должна подменять исходную ошибку и оставлять завершение команды без владельца. */ }
            try { failed?.Invoke(); } catch {/* Наблюдение ошибки не должно оставлять владение задачей без ответственного. */}
        }
        finally
        {
            IsRunning = false;
            try { Changed(); } catch { /* Ошибка подписчика представления не должна оставлять задачу владельца незавершённой. */ }
            try { logger.LogDebug("UI command ended with {Outcome} in {ElapsedMs} ms", outcome, elapsed.ElapsedMilliseconds); scope?.Dispose(); } catch {/* Завершение должно сохраняться при ошибке сборщика. */}
            completion.TrySetResult();
        }
    }
    /// <summary>Немедленно уведомляет привязанные элементы после смены состояния модели владельца без глобального таймера повторного опроса.</summary>
    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    private void Changed()
    {
        PropertyChanged?.Invoke(this, new(null)); NotifyCanExecuteChanged();
    }
    /// <summary>Публикует одно наблюдение закрытия с поддержкой повторного входа, отменяет ввод и ожидает собственную операцию до освобождения источника маркера.</summary>
    /// <remarks>Cancellation and bound-view callbacks may reenter DisposeAsync; they must see the installed
    /// task. Callback failure is observed without bypassing the command drain or masking its actual result.</remarks>
    public ValueTask DisposeAsync()
    {
        if (disposal is not null) return new(disposal);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        disposal = completion.Task; stopping = true;
        _ = StopObservedAsync(completion); return new(completion.Task);
    }
    private async Task StopObservedAsync(TaskCompletionSource completion)
    {
        try
        {
            try { lifetime.Cancel(); }
            catch (Exception error) { LogCloseCallbackFailure(error); }
            try { NotifyCanExecuteChanged(); }
            catch (Exception error) { LogCloseCallbackFailure(error); }
            try { await active; await runner; }
            finally { lifetime.Dispose(); }
            completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
    private void LogCloseCallbackFailure(Exception error)
    {
        try { logger.LogWarning("MVVM command close callback failed with {ExceptionType}", error.GetType().Name); }
        catch { /* Ошибка приёмника не может обойти владение отменой и ожиданием завершения. */ }
    }
}
