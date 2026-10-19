using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>DEP-A19 owned fax settings read/save; uncertain results require explicit reread, never automatic retry.</summary>
public sealed class FaxSettingsViewModel(IFaxPreferenceStore store, ILogger logger) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? operation, disposal;
    private bool closed;
    /// <summary>Last confirmed original row; null until mapping is read.</summary>
    public FaxPreferences? Current { get; private set; }
    /// <summary>One actual owned request remains in flight.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Failed/unconfirmed save requires a new authoritative read before Apply.</summary>
    public bool RequiresReload { get; private set; }
    /// <summary>Safe failure code only.</summary>
    public string Issue { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Confirmed settings only; caller uses them for the original fax page request.</summary>
    public event EventHandler? Changed;
    /// <summary>Repeated concurrent requests share the actual owned read.</summary>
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
    /// <summary>Applies only an explicit detached draft, preserving no-op and cancellation semantics.</summary>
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
    /// <summary>Cancels/joins only this owner's requests; no background SQL worker is detached.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { closed = true; lifetime.Cancel(); if (operation is not null) await operation.ConfigureAwait(false); Changed = null; PropertyChanged = null; lifetime.Dispose(); }
}
