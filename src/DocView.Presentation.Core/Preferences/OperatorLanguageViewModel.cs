using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable owner of the confirmed operator language and detached dialog edits.</summary>
/// <remarks>Call from the owner's UI context. Reads and explicit saves share one finite cancellable operation;
/// only confirmed saves publish Changed. Closing cancels/observes the operation; no other workspace loads are cancelled.</remarks>
public sealed class OperatorLanguageViewModel(IOperatorLanguageStore store, ILogger logger) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? operation, disposal;
    private bool closed, busy;
    /// <summary>Optional same-boundary global preferences; owned/disposed with this operator scope.</summary>
    public MessageSettingsViewModel? MessageSettings { get; } = store is IOperatorMessagePreferences source
        ? new(source.MessagePreferences, logger) : null;
    /// <summary>DEP-A19 fax settings source, owned here and exposed for B's existing native consumer.</summary>
    public FaxSettingsViewModel? FaxSettings { get; } = store is IOperatorFaxPreferences fax
        ? new(fax.FaxPreferences, logger) : null;
    /// <summary>DEP-A19 typed workflow source; each B consumer owns and observes its actual requests.</summary>
    public IWorkflowPreferenceStore? WorkflowPreferences { get; } = (store as IOperatorWorkflowPreferences)?.WorkflowPreferences;
    /// <summary>Confirmed workflow preferences and one owned explicit read/save lifetime.</summary>
    public WorkflowSettingsViewModel? WorkflowSettings { get; } = store is IOperatorWorkflowPreferences workflow
        ? new(workflow.WorkflowPreferences, logger) : null;
    /// <summary>Supported options supplied by the original catalog, with source captions retained.</summary>
    public IReadOnlyList<OperatorLanguageOption> Options { get; private set; } = [];
    /// <summary>Confirmed supported language, or null for absent/unsupported mapping.</summary>
    public string? Current { get; private set; }
    /// <summary>Last confirmed supported UI language; unavailable backend mapping never reinterprets existing UI/input.</summary>
    public string UiLanguage { get; private set; } = "ru";
    /// <summary>Stable safe failure code; contains no provider message or operator data.</summary>
    public string Issue { get; private set; } = "";
    /// <summary>True while one owned catalog/read/save operation is in flight.</summary>
    public bool IsBusy => busy;
    /// <summary>Blocks another Apply after failed/unconfirmed persistence until an explicit authoritative read.</summary>
    public bool RequiresReload { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Published only after a supported read or confirmed save, on the caller's presentation context.</summary>
    public event EventHandler? Changed;
    /// <summary>Rereads authoritative state; repeated concurrent calls share the same observed operation.</summary>
    public Task ReloadAsync()
    {
        if (closed) return Task.CompletedTask;
        if (IsBusy) return operation!;
        busy = true; operation = ReloadCoreAsync(); Notify(); return operation;
    }
    private async Task ReloadCoreAsync()
    {
        await Task.Yield(); // Install ownership before synchronous ports/subscriptions can request close.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); Issue = "";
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
    /// <summary>Confirms one detached choice. Cancel never calls this method; unchanged choices do not write.</summary>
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
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); Issue = "";
        try
        {
            if (!await store.SaveAsync(code, deadline.Token)) { RequiresReload = true; Issue = "Language.MappingUnavailable"; return false; }
            // Confirmed completion wins over a late cancellation. A closed owner does not publish UI state.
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
    /// <summary>Cancels only this owner's read/save and joins it before releasing subscriptions.</summary>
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
