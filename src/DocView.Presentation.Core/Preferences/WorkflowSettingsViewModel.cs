using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Owns confirmed operator workflow preferences, detached edits and one bounded read/save operation.</summary>
/// <remarks>No navigation, retry or fallback write. An uncertain save requires explicit reread before another Apply.</remarks>
public sealed class WorkflowSettingsViewModel(IWorkflowPreferenceStore store, ILogger logger) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? operation, disposal;
    private bool closed;
    /// <summary>Last confirmed immutable settings; null until an existing operator row was read.</summary>
    public WorkflowPreferences? Current { get; private set; }
    /// <summary>Read/save owns this model until the actual operation finishes.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Blocks duplicate/retry after an unknown outcome, until a successful explicit read.</summary>
    public bool RequiresReload { get; private set; }
    /// <summary>Safe resource code, never a provider exception or operator value.</summary>
    public string Issue { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Confirmed read/change only, on the owner's presentation context.</summary>
    public event EventHandler? Changed;
    /// <summary>Reads once per explicit request; overlapping reads share ownership.</summary>
    public Task ReloadAsync()
    {
        if (closed) return Task.CompletedTask;
        if (IsBusy) return operation!;
        IsBusy = true; operation = ReadCoreAsync(); Notify(); return operation;
    }
    private async Task ReadCoreAsync()
    {
        await Task.Yield();
        using var deadline = Deadline(); Issue = "";
        try
        {
            var current = await store.ReadAsync(deadline.Token); current.Validate(); deadline.Token.ThrowIfCancellationRequested();
            if (!closed) { Current = current; RequiresReload = false; Publish(); }
        }
        catch (Exception error) { RequiresReload = true; Fail(error, "Preferences.ReadFailed"); }
        finally { IsBusy = false; Notify(); }
    }
    /// <summary>Applies one detached, validated draft; Cancel/defaults do not call this method.</summary>
    public Task<bool> SaveAsync(WorkflowPreferences next)
    {
        next.Validate();
        if (closed || IsBusy || RequiresReload || Current is null) return Task.FromResult(false);
        if (next == Current) return Task.FromResult(true);
        IsBusy = true; var saving = SaveCoreAsync(Current, next); operation = saving; Notify(); return saving;
    }
    private async Task<bool> SaveCoreAsync(WorkflowPreferences original, WorkflowPreferences next)
    {
        await Task.Yield();
        using var deadline = Deadline(); Issue = "";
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
    { var value = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); value.CancelAfter(TimeSpan.FromSeconds(30)); return value; }
    private void Fail(Exception error, string issue)
    {
        if (!closed) Issue = issue;
        if (error is not OperationCanceledException) logger.LogWarning("Workflow preferences failed ({ExceptionType})", error.GetType().Name);
    }
    private void Publish()
    {
        foreach (EventHandler observer in Changed?.GetInvocationList() ?? [])
            try { observer(this, EventArgs.Empty); }
            catch (Exception error) { logger.LogWarning("Preferences observer failed ({ExceptionType})", error.GetType().Name); }
    }
    private void Notify() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Cancels/joins only this owner's operation, retaining confirmed outcomes and no background work.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        closed = true; lifetime.Cancel();
        if (operation is not null) await operation.ConfigureAwait(false);
        Changed = null; PropertyChanged = null; lifetime.Dispose();
    }
}
