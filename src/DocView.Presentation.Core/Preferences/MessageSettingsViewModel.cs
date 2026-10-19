using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Владеет подтверждёнными глобальными настройками сообщений, отдельными изменениями и одной ограниченной операцией чтения или сохранения.</summary>
/// <remarks>No navigation, retry or fallback write. An uncertain save requires explicit reread before another Apply.</remarks>
public sealed class MessageSettingsViewModel(IMessagePreferenceStore store, ILogger logger) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? operation, disposal;
    private bool closed;
    /// <summary>Последние подтверждённые неизменяемые настройки; null до чтения существующей строки оператора.</summary>
    public MessagePreferences? Current { get; private set; }
    /// <summary>Чтение или сохранение владеет моделью до фактического завершения операции.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Блокирует дублирование и повтор после неизвестного результата до успешного явного чтения.</summary>
    public bool RequiresReload { get; private set; }
    /// <summary>Безопасный код ресурса, никогда не исключение поставщика или значение оператора.</summary>
    public string Issue { get; private set; } = "";
    /// <summary>Указывает, прошла ли последняя ошибка чтения или сохранения через общего владельца диагностики SQL.</summary>
    public bool SqlDiagnosticPublished { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Только подтверждённое чтение или изменение в контексте представления владельца.</summary>
    public event EventHandler? Changed;
    /// <summary>Читает один раз на явный запрос; перекрывающиеся чтения используют общее владение.</summary>
    public Task ReloadAsync()
    {
        if (closed) return Task.CompletedTask;
        if (IsBusy) return operation!;
        IsBusy = true; operation = ReadCoreAsync(); Notify(); return operation;
    }
    private async Task ReadCoreAsync()
    {
        await Task.Yield();
        using var deadline = Deadline(); Issue = ""; SqlDiagnosticPublished = false;
        try
        {
            var current = await store.ReadAsync(deadline.Token); current.Validate(); deadline.Token.ThrowIfCancellationRequested();
            if (!closed) { Current = current; RequiresReload = false; Publish(); }
        }
        catch (Exception error) { RequiresReload = true; Fail(error, "Preferences.ReadFailed"); }
        finally { IsBusy = false; Notify(); }
    }
    /// <summary>Применяет один отдельный проверенный черновик; отмена и исходные значения не вызывают этот метод.</summary>
    public Task<bool> SaveAsync(MessagePreferences next)
    {
        next.Validate();
        if (closed || IsBusy || RequiresReload || Current is null) return Task.FromResult(false);
        if (next == Current) return Task.FromResult(true);
        IsBusy = true; var saving = SaveCoreAsync(Current, next); operation = saving; Notify(); return saving;
    }
    private async Task<bool> SaveCoreAsync(MessagePreferences original, MessagePreferences next)
    {
        await Task.Yield();
        using var deadline = Deadline(); Issue = ""; SqlDiagnosticPublished = false;
        try
        {
            if (!await store.SaveAsync(original, next, deadline.Token))
            { RequiresReload = true; Issue = "Preferences.MappingUnavailable"; return false; }
            if (!closed) { Current = next; Publish(); }
            return true;
        }
        catch (Exception error) { RequiresReload = true; Fail(error, "Preferences.SaveOutcomeUnconfirmed"); return false; }
        finally { IsBusy = false; Notify(); }
    }
    private CancellationTokenSource Deadline()
    { var value = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);  return value; }
    private void Fail(Exception error, string issue)
    {
        if (!closed) Issue = issue;
        SqlDiagnosticPublished = error is ISqlDiagnosticFailure { SqlDiagnosticPublished: true };
        if (!SqlDiagnosticPublished && error is not OperationCanceledException) logger.LogWarning("Message preferences failed ({ExceptionType})", error.GetType().Name);
    }
    private void Publish()
    {
        foreach (EventHandler observer in Changed?.GetInvocationList() ?? [])
            try { observer(this, EventArgs.Empty); }
            catch (Exception error) { logger.LogWarning("Preferences observer failed ({ExceptionType})", error.GetType().Name); }
    }
    private void Notify() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отменяет и дожидается только операции этого владельца, сохраняя подтверждённые результаты и не оставляя фоновой работы.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        closed = true; lifetime.Cancel();
        if (operation is not null) await operation.ConfigureAwait(false);
        Changed = null; PropertyChanged = null; lifetime.Dispose();
    }
}
