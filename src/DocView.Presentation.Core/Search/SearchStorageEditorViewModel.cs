using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Владеет асинхронным определением имени исходного поля хранения без изменения исходного значения критерия.</summary>
/// <remarks>The WPF field editor owns and awaits this controller. One latest slot bounds name reads and rejects late
/// completion after an explicit chooser result or shutdown. Failure leaves the ID visible and the draft unchanged.</remarks>
public sealed class SearchStorageEditorViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CatalogBrowser browser;
    private readonly LatestOperation name = new();
    /// <summary>Отдельное условие, применяемое только точным сеансом XML владельца исходного поиска.</summary>
    public SearchStorageDraft Draft { get; }
    /// <summary>Имя справочника или запасной исходный код.</summary>
    public string Caption { get; private set; }
    /// <summary>Необязательная ошибка чтения, отдельная от проверки пользовательского ввода.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Фиксирует ввод; до LoadNameAsync обращения к справочнику нет.</summary>
    public SearchStorageEditorViewModel(SearchEditorOption option, CatalogBrowser browser)
    { this.browser = browser; Draft = new(option); Caption = Draft.Caption; }
    /// <summary>Определяет только маршрут сохранённого идентификатора; открытие редактора не выбирает и не переписывает его.</summary>
    public Task LoadNameAsync()
    {
        if (Draft.Id is not { } id) return Task.CompletedTask;
        return name.RunAsync(ct => browser.StorageRouteAsync(id, ct), route =>
        { Caption = route.Count == 0 ? Draft.Caption : route[^1].Entry.Caption; Status = route.Count == 0 ? "Исходное хранилище недоступно." : ""; Changed(); },
        _ => { Status = "Имя хранилища недоступно. Исходный код сохранён."; Changed(); }, _ => { });
    }
    /// <summary>Вытесняет любую загрузку имени явным отдельным результатом выбора.</summary>
    public void Choose(StorageDirectoryEntry entry) { name.Cancel(); Draft.Choose(entry); Caption = entry.Caption; Status = ""; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => name.DisposeAsync();
}
