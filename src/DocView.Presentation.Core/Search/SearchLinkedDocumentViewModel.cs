using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Определяет название опоры связанного поиска разрешённым запросом идентификатора только для чтения.</summary>
/// <remarks>The source editor owns this controller. One latest slot rejects a late name after the user types or
/// chooses another document. Provider deadlines/cancellation apply; no Found, work, read-mark or link write occurs.</remarks>
public sealed class SearchLinkedDocumentViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SearchResultsBrowser browser;
    private readonly int employeeId;
    private readonly LatestOperation name = new();
    /// <summary>Отдельное исходное условие, не применяемое при закрытии или отмене.</summary>
    public SearchLinkedDocumentDraft Draft { get; }
    /// <summary>Определённое имя либо сохранённый исходный идентификатор.</summary>
    public string Caption { get; private set; }
    /// <summary>Безопасная необязательная ошибка определения имени, независимая от проверки.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Фиксирует фактического оператора; хранение независимо проверяет его связь с SID.</summary>
    public SearchLinkedDocumentViewModel(SearchEditorOption option, SearchResultsBrowser browser, int employeeId)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId); this.browser = browser; this.employeeId = employeeId; Draft = new(option); Caption = Draft.Caption; }
    /// <summary>Читает только метаданные этой опоры без изменения идентификатора XML и создания неограниченного поиска.</summary>
    public Task LoadNameAsync()
    {
        if (Draft.Id is not { } id) return Task.CompletedTask;
        var context = new AdHocQueryDocumentContext(employeeId, new([new DocumentIdsCriterion([id])], FoundSearchMode.Replace));
        return name.RunAsync(ct => browser.DetailsAsync(context, id, ct), details =>
        { Caption = details is null ? Draft.Caption : SearchLinkedDocumentDraft.CaptionFor(details); Status = details is null ? "Исходный документ недоступен. Код сохранён." : ""; Changed(); },
            _ => { Status = "Не удалось прочитать название документа. Код сохранён."; Changed(); }, _ => { });
    }
    /// <summary>Ввод меняет только следующий текст вложенного поиска, не выбранную опору; делает ожидающее чтение имени недействительным.</summary>
    public void CancelName() => name.Cancel();
    /// <summary>Публикует одну явно выбранную карточку и делает прежний запрос названия недействительным.</summary>
    public void Choose(DocumentDetails details) { name.Cancel(); Draft.Choose(details); Caption = Draft.Caption; Status = ""; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => name.DisposeAsync();
}
