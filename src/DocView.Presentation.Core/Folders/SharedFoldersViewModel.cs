using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимое от среды состояние общего корня и папок, отличное от подставленных идентификаторов FolderNode в Work.</summary>
public sealed class SharedFolderNode : INotifyPropertyChanged
{
    private bool expanded, selected;
    internal SharedFolderNode(SharedFolder? folder = null, bool placeholder = false) { Folder = folder; IsPlaceholder = placeholder; }
    /// <summary>Только подсказка раскрытия; не является действующей папкой или корнем.</summary>
    public bool IsPlaceholder { get; }
    /// <summary>Null обозначает общий корень только для представления; он не может быть назначением включения документа.</summary>
    public SharedFolder? Folder { get; }
    /// <summary>Узнаваемое имя источника с действующими правами и фактическим владельцем без вымышленного корня чужого сотрудника.</summary>
    public string Caption => IsPlaceholder ? "Раскрыть ветку…" : Folder is { } f ? $"{f.Name} — {f.OwnerName} ({(f.Access == SharedFolderAccess.FullAccess ? "полный доступ" : "чтение")})" : "Общие папки";
    /// <summary>Иерархия WPF с отложенной загрузкой; узлы независимы от среды, страницы документов заранее не загружаются.</summary>
    public ObservableCollection<SharedFolderNode> Children { get; } = [];
    /// <summary>Общие документы не считаются непрочитанными сообщениями чужого владельца.</summary>
    public bool HasUnread => false;
    /// <summary>Постоянный идентификатор различает одну физическую папку в навигации Work и Shared.</summary>
    public string AutomationId => IsPlaceholder ? "SharedFolder.Placeholder" : Folder is { } f ? $"SharedFolder.{f.Key.OwnerId}.{f.Key.FolderId}" : "SharedFolder.Root";
    /// <summary>Двустороннее раскрытие дерева; первое раскрытие корня запрашивает только метаданные.</summary>
    public bool IsExpanded { get => expanded; set { expanded = value; Changed(); } }
    /// <summary>Выбранное состояние дерева, восстановленное контроллером.</summary>
    public bool IsSelected { get => selected; internal set { selected = value; Changed(); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
}

/// <summary>Общая навигация и постраничное чтение рабочей области без предоставления обычного права изменения Work.</summary>
/// <remarks>Presentation calls/awaits methods on its context. One replaceable navigation slot and one metadata slot
/// cancel stale requests; generation checks prevent late cards. Each slot is bounded to one owned operation.
/// Close cancels/drains both before providers are released. No timers, automatic read marks or writes.</remarks>
public sealed class SharedFoldersViewModel(SharedFolderService service) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation navigation = new(), card = new();
    private bool closed, selectionActive; private long revision;
    /// <summary>Корень только для представления существует без предварительного чтения общего дерева.</summary>
    public SharedFolderNode Root { get; } = CreateRoot();
    private static SharedFolderNode CreateRoot() { var root = new SharedFolderNode(); root.Children.Add(new(placeholder: true)); return root; }
    private IReadOnlyList<SharedFolderNode>? roots;
    /// <summary>Коллекция корней для существующего TreeView главного окна.</summary>
    public IReadOnlyList<SharedFolderNode> Roots => roots ??= [Root];
    /// <summary>Текущая выбранная фактическая общая папка либо null на общем корне или после отзыва доступа.</summary>
    public SharedFolder? Selected { get; private set; }
    /// <summary>Подтверждённые метаданные текущего включения документа с независимой проверкой доступа.</summary>
    public DocumentDetails? Details { get; private set; }
    /// <summary>Ограниченная текущая страница; строки корней владельцев не выдумываются.</summary>
    public IReadOnlyList<WorkDocument> Documents { get; private set; } = [];
    /// <summary>Контекст просмотра конкретного источника, независимо защищаемый каждым адаптером.</summary>
    public SharedDocumentContext? ReadContext => Selected is { } folder ? new(folder.Key) : null;
    /// <summary>Текущее чтение дерева или списка владеет своим местом запроса.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Текущее чтение одной карточки владеет своим местом запроса.</summary>
    public bool IsCardBusy { get; private set; }
    /// <summary>Безопасное состояние отсутствия данных, загрузки или доступа.</summary>
    public string Status { get; private set; } = "Раскройте общие папки.";
    /// <summary>Ошибки зависимостей не раскрывают SQL и личные подписи.</summary>
    public string Error { get; private set; } = "";
    /// <summary>Смещение текущей страницы.</summary>
    public int Offset { get; private set; }
    /// <summary>Признак следующей порции от поставщика, а не предполагаемое общее число.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Серверный порядок для профиля отображения этого источника.</summary>
    public DocumentSort Sort { get; private set; } = DocumentSort.Default;
    /// <summary>Успешно ли прочитаны метаданные корня.</summary>
    public bool Loaded { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Читает общие имена только при первом явном раскрытии корня; обновление использует достоверные данные.</summary>
    public Task ExpandAsync() => Loaded || closed ? Task.CompletedTask : RefreshAsync();
    /// <summary>Устанавливает порядок стиля рабочей области владельца перед выбором, ничего здесь не сохраняя.</summary>
    public void ConfigureSort(DocumentSort sort) => Sort = sort;
    /// <summary>Выбирает текущий узел дерева и запускает только его первую страницу, немедленно очищая прежнюю карточку.</summary>
    public Task SelectAsync(SharedFolderNode node)
    {
        if (closed || node.IsPlaceholder || !Flatten().Contains(node)) return Task.CompletedTask;
        selectionActive = true;
        foreach (var item in Flatten()) item.IsSelected = ReferenceEquals(item, node);
        Selected = node.Folder; Offset = 0; ClearCard(); Documents = []; HasMore = false; Error = ""; revision++;
        if (node.Folder is null) { Changed(); return ExpandAsync(); }
        return LoadPageAsync(0);
    }
    /// <summary>Повторно проверяет навигацию и выбранную папку; отзыв разрешения очищает устаревшие строки вместо показа прежнего содержимого.</summary>
    public Task RefreshAsync(CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask; var key = Selected?.Key; long current = ++revision; ClearCard(); Documents = []; HasMore = false; Error = "";
        return navigation.RunAsync(async ct =>
        {
            var rows = await service.ReadFoldersAsync(ct); var selected = rows.SingleOrDefault(x => x.Key == key);
            var page = selected is null ? null : await service.ReadDocumentsAsync(selected.Key, new(Offset, sort: Sort), ct);
            return (rows, selected, page);
        }, result =>
        {
            if (current != revision) return; BuildTree(result.rows); Loaded = true; Selected = result.page is null ? null : result.selected;
            if (key is not null && Selected is null) { Documents = []; Offset = 0; Status = "Общая папка больше недоступна."; }
            else ApplyPage(result.page); Changed();
        }, Failure, value => { IsBusy = value; Changed(); }, token);
    }
    /// <summary>Меняет порядок всего списка и начинает с нулевой страницы, не ограничивая сортировку видимыми строками.</summary>
    public Task SetSortAsync(DocumentSort sort) { Sort = sort; return LoadPageAsync(0); }
    /// <summary>Меняет одну ограниченную страницу; прежнее содержимое и карточка немедленно становятся недействительными.</summary>
    public Task PageAsync(int direction) => direction == 1 && HasMore ? LoadPageAsync(Offset + 100) : direction == -1 && Offset > 0 ? LoadPageAsync(Math.Max(0, Offset - 100)) : Task.CompletedTask;
    /// <summary>Добавляет одну разрешённую страницу и сохраняет выбранную карточку при обычной ошибке чтения.</summary>
    public Task LoadMoreAsync()
    {
        if (closed || IsBusy || !HasMore || Selected is not { } folder) return Task.CompletedTask;
        int next = checked(Offset + 100); var request = new PageRequest(next, sort: Sort);
        return navigation.RunAsync(ct => service.ReadDocumentsAsync(folder.Key, request, ct), page =>
        {
            if (page is null) { Selected = null; ClearCard(); ApplyPage(null); return; }
            Documents = Documents.Concat(page.Items).DistinctBy(row => row.WorkItemId).ToArray();
            Offset = next; HasMore = page.HasMore; Error = ""; Status = $"Документы: {Documents.Count}."; Changed();
        }, _ => { Error = "Не удалось дочитать общую папку. Повторите загрузку."; Changed(); }, value => { IsBusy = value; Changed(); });
    }
    private Task LoadPageAsync(int offset)
    {
        if (closed || Selected is not { } folder) return Task.CompletedTask; Offset = offset; long current = ++revision; ClearCard(); Documents = []; HasMore = false; Error = ""; Status = "Загрузка общей папки…";
        return navigation.RunAsync(ct => service.ReadDocumentsAsync(folder.Key, new(offset, sort: Sort), ct), page => { if (current != revision) return; if (page is null) Selected = null; ApplyPage(page); }, Failure, value => { IsBusy = value; Changed(); });
    }
    /// <summary>Читает только видимую строку; позднее завершение выбора не публикуется в другом источнике.</summary>
    public Task SelectDocumentAsync(int id)
    {
        if (closed || Selected is not { } folder || Documents.All(x => x.DocumentId != id)) return Task.CompletedTask; long current = ++revision; ClearCard();
        return card.RunAsync(ct => service.ReadDocumentAsync(folder.Key, id, ct), value => { if (current != revision) return; Details = value; if (value is null) Error = "Документ больше недоступен."; Changed(); }, Failure, value => { IsCardBusy = value; Changed(); });
    }
    /// <summary>Сбрасывает предпосылки загрузки содержимого, когда множественный выбор или смена источника отменяют выбор одной карточки.</summary>
    public void ClearDocumentSelection() { revision++; ClearCard(); Changed(); }
    /// <summary>Делает прежние чтения недействительными при переходе к Work, Catalog или Search.</summary>
    public void Cancel()
    {
        revision++; navigation.Cancel(); selectionActive = false;
        foreach (var node in Flatten()) node.IsSelected = false;
        ClearCard(); Changed();
    }
    private void ClearCard() { card.Cancel(); Details = null; }
    private void ApplyPage(DocumentPage? page) { Documents = page?.Items ?? []; HasMore = page?.HasMore ?? false; Status = page is null ? "Выберите общую папку." : Documents.Count == 0 ? "В папке нет доступных документов." : $"Документы {Offset + 1}–{Offset + Documents.Count}"; Changed(); }
    private void Failure(Exception error) { Documents = []; Details = null; HasMore = false; Error = "Не удалось загрузить общий доступ. Обновите данные."; Changed(); }
    private void BuildTree(IReadOnlyList<SharedFolder> rows)
    {
        var previous = Flatten().ToDictionary(x => x.AutomationId, x => x.IsExpanded); var nodes = rows.ToDictionary(x => x.Key, x => new SharedFolderNode(x)); Root.Children.Clear();
        foreach (var row in rows.OrderBy(x => x.Key.OwnerId).ThenBy(x => x.SortOrder))
        {
            var node = nodes[row.Key]; if (previous.TryGetValue(node.AutomationId, out var expanded)) node.IsExpanded = expanded;
            node.IsSelected = selectionActive && row.Key == Selected?.Key; if (row.ParentId is { } parent) nodes[new(row.Key.OwnerId, parent)].Children.Add(node); else Root.Children.Add(node);
        }
    }
    private IEnumerable<SharedFolderNode> Flatten() { var pending = new Stack<SharedFolderNode>(); pending.Push(Root); while (pending.TryPop(out var node)) { yield return node; foreach (var child in node.Children.Reverse()) pending.Push(child); } }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отменяет собственные чтения и ожидает их завершения; не владеет общими поставщиками и контроллерами содержимого главного окна.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; revision++; await navigation.DisposeAsync(); await card.DisposeAsync(); }
}
