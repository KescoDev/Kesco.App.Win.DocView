using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимый владелец подтверждённого языка оператора и отдельных правок окна настроек.</summary>
/// <remarks>Call from the owner's UI context. Reads and explicit saves share one finite cancellable operation;
/// only confirmed saves publish Changed. Closing cancels/observes the operation; no other workspace loads are cancelled.</remarks>
public sealed class OperatorLanguageViewModel(IOperatorLanguageStore store, ILogger logger) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? operation, disposal;
    private bool closed, busy;
    /// <summary>Необязательные общие настройки той же границы; принадлежат этой области оператора и освобождаются с ней.</summary>
    public MessageSettingsViewModel? MessageSettings { get; } = store is IOperatorMessagePreferences source
        ? new(source.MessagePreferences, logger) : null;
    /// <summary>Источник настроек факса, принадлежащий этому объекту и предоставляемый существующему потребителю внешнего кода.</summary>
    public FaxSettingsViewModel? FaxSettings { get; } = store is IOperatorFaxPreferences fax
        ? new(fax.FaxPreferences, logger) : null;
    /// <summary>Источник типизированного рабочего процесса; каждый потребитель владеет фактическими запросами и наблюдает их.</summary>
    public IWorkflowPreferenceStore? WorkflowPreferences { get; } = (store as IOperatorWorkflowPreferences)?.WorkflowPreferences;
    /// <summary>Подтверждённые настройки рабочего процесса и одно собственное время жизни явного чтения или сохранения.</summary>
    public WorkflowSettingsViewModel? WorkflowSettings { get; } = store is IOperatorWorkflowPreferences workflow
        ? new(workflow.WorkflowPreferences, logger) : null;
    /// <summary>Поддерживаемые варианты из исходного каталога с сохранением исходных названий.</summary>
    public IReadOnlyList<OperatorLanguageOption> Options { get; private set; } = [];
    /// <summary>Подтверждённый поддерживаемый язык либо null при отсутствующем или неподдерживаемом соответствии.</summary>
    public string? Current { get; private set; }
    /// <summary>Последний подтверждённый поддерживаемый язык интерфейса; недоступное соответствие поставщика не меняет смысл существующего интерфейса и ввода.</summary>
    public string UiLanguage { get; private set; } = "ru";
    /// <summary>Устойчивый безопасный код ошибки без сообщения поставщика и данных оператора.</summary>
    public string Issue { get; private set; } = "";
    /// <summary>Истина при выполнении одной собственной операции каталога, чтения или сохранения.</summary>
    public bool IsBusy => busy;
    /// <summary>Блокирует повторное применение после неудачного или неподтверждённого сохранения до явного достоверного чтения.</summary>
    public bool RequiresReload { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Публикуется только после поддерживаемого чтения или подтверждённого сохранения в контексте представления вызывающего.</summary>
    public event EventHandler? Changed;
    /// <summary>Перечитывает достоверное состояние; повторные одновременные вызовы совместно ожидают одну наблюдаемую операцию.</summary>
    public Task ReloadAsync()
    {
        if (closed) return Task.CompletedTask;
        if (IsBusy) return operation!;
        busy = true; operation = ReloadCoreAsync(); Notify(); return operation;
    }
    private async Task ReloadCoreAsync()
    {
        await Task.Yield(); // Устанавливаем владение до того, как синхронные порты и подписки смогут запросить закрытие.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        Issue = "";
        try
        {
            var options = await store.ReadOptionsAsync(deadline.Token);
            var current = await store.ReadAsync(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            if (closed) return;
            Options = Array.AsReadOnly(options.Where(x => OperatorLanguage.IsSupported(x.Code)).DistinctBy(x => x.Code).ToArray());
            Current = OperatorLanguage.IsSupported(current) ? current : null;
            RequiresReload = false;
            if (Current is null) Issue = "Language.MappingUnavailable";
            else { UiLanguage = Current; PublishChanged(); }
        }
        catch (Exception error) { RequiresReload = true; Fail(error, "Language.ReadFailed"); }
        finally { busy = false; Notify(); }
    }
    /// <summary>Подтверждает один отдельный выбор. Отмена не вызывает метод; неизменённый выбор не записывается.</summary>
    public Task<bool> SaveAsync(string code)
    {
        if (closed || IsBusy || RequiresReload || !Options.Any(x => x.Code == code) || !OperatorLanguage.IsSupported(code)) return Task.FromResult(false);
        if (code == Current) return Task.FromResult(true);
        busy = true; var saving = SaveCoreAsync(code); operation = saving; Notify(); return saving;
    }
    private async Task<bool> SaveCoreAsync(string code)
    {
        await Task.Yield();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        Issue = "";
        try
        {
            if (!await store.SaveAsync(code, deadline.Token)) { RequiresReload = true; Issue = "Language.MappingUnavailable"; return false; }
            // Подтверждённое завершение важнее поздней отмены. Закрытый владелец не публикует состояние интерфейса.
            if (!closed) { Current = code; UiLanguage = code; PublishChanged(); }
            return true;
        }
        catch (Exception error) { RequiresReload = true; Fail(error, "Language.SaveOutcomeUnconfirmed"); return false; }
        finally { busy = false; Notify(); }
    }
    private void Fail(Exception error, string issue)
    {
        if (!closed) Issue = issue;
        if (error is not OperationCanceledException) logger.LogWarning("Operator language operation failed ({ExceptionType})", error.GetType().Name);
    }
    private void Notify() => PropertyChanged?.Invoke(this, new(null));
    private void PublishChanged()
    {
        foreach (EventHandler observer in Changed?.GetInvocationList() ?? [])
            try { observer(this, EventArgs.Empty); }
            catch (Exception error) { logger.LogWarning("Language presentation observer failed ({ExceptionType})", error.GetType().Name); }
    }
    /// <summary>Отменяет только чтение или сохранение этого владельца и ожидает его до освобождения подписок.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        closed = true; lifetime.Cancel();
        if (operation is not null) await operation.ConfigureAwait(false);
        if (MessageSettings is not null) await MessageSettings.DisposeAsync().ConfigureAwait(false);
        if (FaxSettings is not null) await FaxSettings.DisposeAsync().ConfigureAwait(false);
        if (WorkflowSettings is not null) await WorkflowSettings.DisposeAsync().ConfigureAwait(false);
        Changed = null; PropertyChanged = null; lifetime.Dispose();
    }
}
