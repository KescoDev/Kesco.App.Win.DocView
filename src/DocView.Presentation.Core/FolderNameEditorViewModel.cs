using System.ComponentModel;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Bound name-entry draft and save command shared by create/rename Views in either UI framework.</summary>
/// <remarks>The underlying operation owns validation and the captured write destination. This ViewModel owns
/// editable text, derived availability/status and its command; disposal cancels the operation before joining
/// the command. IsComplete requests the owning View's close without exposing a Window or calling Close.</remarks>
public sealed class FolderNameEditorViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IFolderNameEditor operation;
    private string name;
    private bool stopping;
    private Task? disposal;
    /// <summary>Seeds the detached draft; creating this model performs no writes.</summary>
    public FolderNameEditorViewModel(IFolderNameEditor operation, ILogger logger)
    {
        this.operation = operation; name = operation.InitialName;
        SaveCommand = new((_, _) => operation.SaveAsync(Name), logger, _ => CanEdit);
        operation.PropertyChanged += Changed; SaveCommand.PropertyChanged += Changed;
    }
    /// <summary>Exact user input; creation/rename normalization remains in the existing business operation.</summary>
    public string Name
    {
        get => name;
        set { if (name == value) return; name = value ?? ""; PropertyChanged?.Invoke(this, new(nameof(Name))); }
    }
    /// <summary>A failed uncertain write cannot be retried until the parent reconciles authoritative state.</summary>
    public bool CanEdit => !stopping && !operation.IsBusy && !operation.RequiresRefresh && !operation.IsComplete && !SaveCommand.IsRunning;
    /// <summary>Read-only during a write; command CanExecute prevents duplicate confirmation independently of the View.</summary>
    public bool IsInputEnabled => !stopping && !operation.IsBusy && !operation.RequiresRefresh;
    /// <summary>Bound inline status, including unexpected command failures without raw diagnostics.</summary>
    public string Status => operation.IsBusy ? "Сохранение…" : operation.Error.Length > 0 ? operation.Error : SaveCommand.Error;
    /// <summary>Confirmed successful completion; the UI adapter decides how to close its owned window.</summary>
    public bool IsComplete => operation.IsComplete;
    /// <summary>Observed save; original operation still owns its transaction, cancellation and uncertain outcome.</summary>
    public AsyncUiCommand SaveCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(object? sender, PropertyChangedEventArgs args)
    { PropertyChanged?.Invoke(this, new(null)); SaveCommand.NotifyCanExecuteChanged(); }
    /// <summary>Cancels/drains the operation then the command and detaches all state observation; idempotent.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= CloseAsync());
    private async Task CloseAsync()
    {
        stopping = true; Changed(this, new(null));
        try { await operation.DisposeAsync(); }
        finally
        {
            await SaveCommand.DisposeAsync(); operation.PropertyChanged -= Changed; SaveCommand.PropertyChanged -= Changed;
        }
    }
}
