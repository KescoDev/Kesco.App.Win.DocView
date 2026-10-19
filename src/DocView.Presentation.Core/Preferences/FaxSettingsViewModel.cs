using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Собственное чтение и сохранение настроек факса; неизвестный исход требует явного перечитывания, а не автоматического повтора.</summary>
public sealed class FaxSettingsViewModel(IFaxPreferenceStore store, ILogger logger) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? operation, disposal;
    private bool closed;
    /// <summary>Последняя подтверждённая исходная строка; null до чтения сопоставления.</summary>
    public FaxPreferences? Current { get; private set; }
    /// <summary>Один фактический собственный запрос ещё выполняется.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Неудачное или неподтверждённое сохранение требует нового достоверного чтения перед применением.</summary>
    public bool RequiresReload { get; private set; }
    /// <summary>Только безопасный код ошибки.</summary>
    public string Issue { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Только подтверждённые настройки; вызывающий использует их для исходного запроса страницы факса.</summary>
    public event EventHandler? Changed;
    /// <summary>Повторные одновременные запросы разделяют фактическое собственное чтение.</summary>
    public Task ReloadAsync()
    { if (closed) return Task.CompletedTask; if (IsBusy) return operation!; IsBusy = true; operation = ReadCoreAsync(); Notify(); return operation; }
    private async Task ReadCoreAsync()
    {
        await Task.Yield(); using var deadline = Deadline(); Issue = "";
        try { var value = await store.ReadAsync(deadline.Token); deadline.Token.ThrowIfCancellationRequested();
            if (!closed) { Current = value; RequiresReload = false; Publish(); } }
        catch (Exception error) { RequiresReload = true; Fail(error, "Preferences.ReadFailed"); }
        finally { IsBusy = false; Notify(); }
    }
    /// <summary>Применяет только явный независимый черновик, сохраняя отсутствие изменений и правила отмены.</summary>
    public Task<bool> SaveAsync(FaxPreferences value)
    {
        if (closed || IsBusy || RequiresReload || Current is null) return Task.FromResult(false);
        if (value == Current) return Task.FromResult(true);
        IsBusy = true; var saving = SaveCoreAsync(Current, value); operation = saving; Notify(); return saving;
    }
    private async Task<bool> SaveCoreAsync(FaxPreferences original, FaxPreferences value)
    {
        await Task.Yield(); using var deadline = Deadline(); Issue = "";
        try { if (!await store.SaveAsync(original, value, deadline.Token)) { RequiresReload = true; Issue = "Preferences.MappingUnavailable"; return false; }
            if (!closed) { Current = value; Publish(); } return true; }
        catch (Exception error) { RequiresReload = true; Fail(error, "Preferences.SaveOutcomeUnconfirmed"); return false; }
        finally { IsBusy = false; Notify(); }
    }
    private CancellationTokenSource Deadline()
    { var value = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); value.CancelAfter(TimeSpan.FromSeconds(30)); return value; }
    private void Fail(Exception error, string issue)
    { if (!closed) Issue = issue; if (error is not OperationCanceledException) logger.LogWarning("Fax preferences failed ({ExceptionType})", error.GetType().Name); }
    private void Publish()
    {
        foreach (EventHandler observer in Changed?.GetInvocationList() ?? [])
            try { observer(this, EventArgs.Empty); } catch (Exception error) { logger.LogWarning("Fax preference observer failed ({ExceptionType})", error.GetType().Name); }
    }
    private void Notify() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отменяет только запросы этого владельца и ожидает их завершения; отдельного фонового обработчика SQL не остаётся.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { closed = true; lifetime.Cancel(); if (operation is not null) await operation.ConfigureAwait(false); Changed = null; PropertyChanged = null; lifetime.Dispose(); }
}
