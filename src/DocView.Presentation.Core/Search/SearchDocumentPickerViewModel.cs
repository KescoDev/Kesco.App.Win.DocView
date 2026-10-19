using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый от среды процесс SelectDocUniversal только для чтения единственной опоры поиска связанных документов.</summary>
/// <remarks>An owned View supplies reviewed criteria and awaits commands on its presentation context. Three latest
/// slots serialize page, card and acceptance reads; a selection/page change invalidates every older completion.
/// Providers own deadlines and independently recheck authorization and predicate membership. No Found mutations,
/// Work capabilities, read marks, send permissions or database locks are acquired. Dispose drains all slots.</remarks>
public sealed class SearchDocumentPickerViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly SearchResultsBrowser browser;
    private readonly LatestOperation page = new(), card = new(), acceptance = new();
    private long revision;
    private bool closed;
    private string pageStatus = "";
    /// <summary>Зафиксированная проверенная область чтения; изменение условий создаёт новое окно выбора, не меняя этот контекст.</summary>
    public AdHocQueryDocumentContext Context { get; }
    /// <summary>Строки, прочитанные ограниченными порциями; сохранённые строки не дают постоянного доступа.</summary>
    public IReadOnlyList<FoundDocument> Documents { get; private set; } = [];
    /// <summary>Текущее смещение страницы поставщика.</summary>
    public int Offset { get; private set; }
    /// <summary>Признак следующей порции поставщика без подсчёта всех результатов.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Истина только после успешного чтения первой страницы, включая подтверждённый пустой результат.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Запрос страницы владеет местом навигации.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Загружается только следующая порция; существующие строки и карточка остаются доступными для взаимодействия.</summary>
    public bool IsAppending { get; private set; }
    /// <summary>Текущий запрос метаданных владеет местом выбора.</summary>
    public bool IsSelecting { get; private set; }
    /// <summary>Выполняется окончательная повторная проверка; представление должно блокировать повторный ввод OK.</summary>
    public bool IsAccepting { get; private set; }
    /// <summary>Явный идентификатор текущей страницы, а не автоматический выбор первой строки.</summary>
    public int? SelectedId { get; private set; }
    /// <summary>Разрешённая карточка текущего выбора, также используемая ограниченными её контекстом предпросмотром, лицами и связями.</summary>
    public DocumentDetails? Details { get; private set; }
    /// <summary>Выбор подтверждается только после текущего чтения метаданных; OK выполняет ещё одно чтение.</summary>
    public bool CanAccept => !closed && !IsBusy && !IsSelecting && !IsAccepting && Details is not null;
    /// <summary>Безопасные сообщения о чтении, пустом результате и целостности; при нарушении целостности исходные строки остаются видимыми.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Фиксирует уже проверенный запрос и фактического оператора без запуска операций базы данных.</summary>
    public SearchDocumentPickerViewModel(SearchResultsBrowser browser, int employeeId, FoundCriteriaSearch query)
    { this.browser = browser; Context = new(employeeId, query); }
    /// <summary>Заменяет одну ограниченную область просмотра, сразу очищает прежнюю карточку и не выбирает первую строку.</summary>
    public Task LoadPageAsync(int offset = 0, CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask;
        var request = new PageRequest(offset); revision++; ClearSelection(); IsAppending = false;
        Documents = []; HasMore = false; Loaded = false; pageStatus = ""; Status = "Загрузка документов…"; Changed();
        return page.RunAsync(async ct => { using var route = DatabaseActivity.RoutePanel(this, "List"); return await browser.DocumentsAsync(Context, request, ct); }, value =>
        {
            Documents = value.Items; HasMore = value.HasMore; Offset = offset; Loaded = true;
            pageStatus = value.Items.Any(x => x.ContentMissing || x.SignatureWithoutForm)
                ? "Ошибка целостности: есть документ без содержимого или подпись без формы. Результаты сохранены."
                : value.Items.Count == 0 ? "Документы не найдены." : "";
            Status = pageStatus;
            Changed();
        }, _ => { Status = "Не удалось прочитать документы. Повторите загрузку."; Changed(); },
            busy => { IsBusy = busy; Changed(); }, token);
    }
    /// <summary>Добавляет одну страницу поставщика без сброса выбранной карточки; обновление вытесняет это чтение.</summary>
    public Task LoadMoreAsync(CancellationToken token = default)
    {
        if (closed || IsBusy || !HasMore || !Loaded) return Task.CompletedTask;
        int next = checked(Offset + 100);
        IsAppending = true;
        return page.RunAsync(async ct =>
        {
            using var route = DatabaseActivity.RoutePanel(this, "List");
            return await browser.DocumentsAsync(Context, new PageRequest(next), ct);
        }, value =>
        {
            Documents = Documents.Concat(value.Items).DistinctBy(row => row.DocumentId).ToArray();
            Offset = next; HasMore = value.HasMore;
            pageStatus = Documents.Any(row => row.ContentMissing || row.SignatureWithoutForm)
                ? "Ошибка целостности: есть документ без содержимого или подпись без формы. Результаты сохранены." : "";
            Status = pageStatus; Changed();
        }, _ => { Status = "Не удалось дочитать документы. Повторите загрузку."; Changed(); },
            busy => { IsBusy = busy; if (!busy) IsAppending = false; Changed(); }, token);
    }
    /// <summary>Повторно проверяет один явный выбор текущей страницы; поздние метаданные не заменяют новую карточку.</summary>
    public Task SelectAsync(int? id, CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask;
        revision++; ClearSelection();
        if (IsBusy && !IsAppending || id is null || !Documents.Any(x => x.DocumentId == id)) { Changed(); return Task.CompletedTask; }
        SelectedId = id; Status = pageStatus; Changed();
        return card.RunAsync(async ct => { using var route = DatabaseActivity.RoutePanel(this, "List"); return await browser.DetailsAsync(Context, id.Value, ct); }, details =>
        { Details = details; if (details is null) Status = "Документ больше не входит в доступный результат."; Changed(); },
            _ => { Status = "Не удалось прочитать выбранный документ."; Changed(); },
            busy => { IsSelecting = busy; Changed(); }, token);
    }
    /// <summary>Возвращает одну карточку с заново проверенным доступом либо null; отмена, смена страницы и отзыв доступа не возвращают устаревший выбор.</summary>
    public async Task<DocumentDetails?> AcceptAsync(CancellationToken token = default)
    {
        if (!CanAccept || Details is not { } snapshot) return null;
        long expected = revision; DocumentDetails? accepted = null;
        await acceptance.RunAsync(async ct => { using var route = DatabaseActivity.RoutePanel(this, "List"); return await browser.DetailsAsync(Context, snapshot.DocumentId, ct); }, details =>
        {
            if (expected != revision || SelectedId != snapshot.DocumentId) return;
            accepted = Details = details;
            if (details is null) Status = "Документ больше не доступен по этому запросу. Выберите другой.";
            Changed();
        }, _ => { Status = "Не удалось подтвердить выбор документа. Повторите после обновления."; Changed(); },
            busy => { IsAccepting = busy; Changed(); }, token);
        return !closed && !token.IsCancellationRequested && expected == revision ? accepted : null;
    }
    private void ClearSelection()
    { card.Cancel(); acceptance.Cancel(); SelectedId = null; Details = null; }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Делает подтверждения недействительными и ожидает чтения до освобождения представлением зависимостей предпросмотра и поставщика.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true; revision++; page.Cancel(); ClearSelection();
        await Task.WhenAll(page.DisposeAsync().AsTask(), card.DisposeAsync().AsTask(), acceptance.DisposeAsync().AsTask());
    }
}
