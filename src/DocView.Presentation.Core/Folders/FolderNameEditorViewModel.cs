using System.ComponentModel;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Черновик ввода имени с привязкой и команда сохранения для представлений создания и переименования обеих сред интерфейса.</summary>
/// <remarks>The underlying operation owns validation and the captured write destination. This ViewModel owns
/// editable text, derived availability/status and its command; disposal cancels the operation before joining
/// the command. IsComplete requests the owning View's close without exposing a Window or calling Close.</remarks>
public sealed class FolderNameEditorViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IFolderNameEditor operation;
    private string name;
    private bool stopping;
    private Task? disposal;
    /// <summary>Инициализирует отдельный черновик; создание модели не выполняет записей.</summary>
    public FolderNameEditorViewModel(IFolderNameEditor operation, ILogger logger)
    {
        this.operation = operation; name = operation.InitialName;
        SaveCommand = new((_, _) => operation.SaveAsync(Name), logger, _ => CanEdit);
        operation.PropertyChanged += Changed; SaveCommand.PropertyChanged += Changed;
    }
    /// <summary>Точный пользовательский ввод; нормализация создания и переименования остаётся в существующей деловой операции.</summary>
    public string Name
    {
        get => name;
        set { if (name == value) return; name = value ?? ""; PropertyChanged?.Invoke(this, new(nameof(Name))); }
    }
    /// <summary>Неудачную запись с неопределённым исходом нельзя повторять до сверки достоверного состояния родителем.</summary>
    public bool CanEdit => !stopping && !operation.IsBusy && !operation.RequiresRefresh && !operation.IsComplete && !SaveCommand.IsRunning;
    /// <summary>Только для чтения во время записи; CanExecute команды предотвращает повторное подтверждение независимо от представления.</summary>
    public bool IsInputEnabled => !stopping && !operation.IsBusy && !operation.RequiresRefresh;
    /// <summary>Встроенное состояние с привязкой, включая неожиданные ошибки команды без исходной диагностики.</summary>
    public string Status => operation.IsBusy ? "Сохранение…" : operation.Error.Length > 0 ? operation.Error : SaveCommand.Error;
    /// <summary>Подтверждённое успешное завершение; адаптер интерфейса определяет способ закрытия собственного окна.</summary>
    public bool IsComplete => operation.IsComplete;
    /// <summary>Наблюдаемое сохранение; исходная операция по-прежнему владеет транзакцией, отменой и неопределённым исходом.</summary>
    public AsyncUiCommand SaveCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(object? sender, PropertyChangedEventArgs args)
    { PropertyChanged?.Invoke(this, new(null)); SaveCommand.NotifyCanExecuteChanged(); }
    /// <summary>Отменяет и ожидает операцию, затем команду и отсоединяет все наблюдения состояния; повторный вызов безопасен.</summary>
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
