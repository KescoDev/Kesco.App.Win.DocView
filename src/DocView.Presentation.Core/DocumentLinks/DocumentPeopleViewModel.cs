using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Одно отдельное отменяемое подменю лиц DocGrid для зафиксированного разрешённого документа.</summary>
/// <remarks>Owned by the main View while the context menu is open; it cancels/drains on dismissal or
/// workspace change. One LatestOperation slot serializes reads and rejects late completions.
/// It never writes links, settings or work placements. The View owns/awaits every returned Task.</remarks>
public sealed class DocumentPeopleViewModel(CatalogBrowser browser, DocumentReadContext context, int documentId) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation load = new();
    /// <summary>Зафиксированный исходный документ; навигация должна повторно проверить его с фильтрами каталога.</summary>
    public int DocumentId => documentId;
    /// <summary>Зафиксированный исходный контекст; владеющий View отменяет подменю при изменении контекста.</summary>
    public DocumentReadContext Context => context;
    /// <summary>Только текущая ограниченная разрешённая страница лиц.</summary>
    public IReadOnlyList<LookupEntry> Items { get; private set; } = [];
    /// <summary>Текущее положение страницы.</summary>
    public int Offset { get; private set; }
    /// <summary>Поставщик вернул строку следующей страницы.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Активно текущее заменяющее чтение.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Безопасные сведения о загрузке и ошибках внутри подменю.</summary>
    public string Status { get; private set; } = "Загрузка…";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Читает другую явно запрошенную страницу; смена документа требует нового зафиксированного контроллера.</summary>
    public Task ReadAsync(int offset = 0) => load.RunAsync(token => browser.DocumentPeopleAsync(context, documentId, new(offset), token), page =>
    { Items = page.Items; Offset = offset; HasMore = page.HasMore; Status = Items.Count == 0 ? "Лица документа недоступны." : ""; },
        _ => { Items = []; HasMore = false; Status = "Не удалось загрузить лица документа."; }, busy => { IsBusy = busy; PropertyChanged?.Invoke(this, new(null)); });
    /// <summary>Немедленно делает устаревшие пункты меню недействительными; затем владелец ожидает освобождения.</summary>
    public void Cancel() => load.Cancel();
    /// <summary>Ожидает свою единственную активную зависимость до освобождения общих служб приложения.</summary>
    public ValueTask DisposeAsync() => load.DisposeAsync();
}
