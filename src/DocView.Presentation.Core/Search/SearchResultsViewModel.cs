using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый корень «Найденные» или дочерний сохранённый запрос в общем дереве навигации прежнего приложения.</summary>
public sealed class SearchNavigationNode : INotifyPropertyChanged
{
    private bool expanded, selected;
    internal SearchNavigationNode(int employeeId, string caption, int? queryId = null, bool placeholder = false)
    {
        EmployeeId = employeeId; Caption = caption; QueryId = queryId; IsPlaceholder = placeholder;
        if (queryId is null && !placeholder) Children.Add(new(employeeId, "Раскрыть ветку…", placeholder: true));
    }
    /// <summary>Владелец узла; поставщики независимо проверяют права.</summary>
    public int EmployeeId { get; }
    /// <summary>Null обозначает сохранённый корень «Найденные», иначе это отложенно читаемый запрос в исходном XML.</summary>
    public int? QueryId { get; }
    /// <summary>Название источника или сохранённого запроса; его текст запрещено записывать в журнал.</summary>
    public string Caption { get; }
    /// <summary>Подсказка раскрытия, не исполняемый запрос.</summary>
    public bool IsPlaceholder { get; }
    /// <summary>Корни «Найденные» не имеют счётчиков непрочитанного рабочих папок.</summary>
    public bool HasUnread => false;
    /// <summary>Только названия, ограниченные одной порцией непосредственных потомков.</summary>
    public ObservableCollection<SearchNavigationNode> Children { get; } = [];
    /// <summary>Признак успешной загрузки названий непосредственных запросов.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Текущее смещение порции непосредственных потомков.</summary>
    public int Offset { get; private set; }
    /// <summary>Наличие следующей порции непосредственных потомков.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Устойчивый селектор дерева, независимый от сохранённого названия.</summary>
    public string AutomationId => IsPlaceholder ? "Found.Placeholder" : $"Found.{EmployeeId}." + (QueryId?.ToString() ?? "Root");
    /// <summary>Раскрытие под управлением представления без предварительного чтения XML.</summary>
    public bool IsExpanded { get => expanded; set { expanded = value; Changed(); } }
    /// <summary>Выделение навигации, восстановленное контроллером.</summary>
    public bool IsSelected { get => selected; internal set { selected = value; Changed(); } }
    internal void Apply(SavedQueryPage page, int offset)
    {
        Children.Clear(); foreach (var query in page.Items) Children.Add(new(EmployeeId, query.Name, query.Id));
        Offset = offset; HasMore = page.HasMore; Loaded = true; Changed();
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Независимый контроллер чтения раздела «Найденные» в общей таблице и выполнения проверенных сохранённых запросов.</summary>
/// <remarks>View calls on its presentation context and awaits tasks. Independent latest-operation slots serialize
/// navigation/analysis, metadata and lazy tree reads; superseded completion cannot publish. Pure bounded XML analysis
/// runs off that context. No timer, found-set write, implicit omission, unrestricted query or Work mutation occurs.
/// Disposal cancels and drains every slot before composition disposes providers.</remarks>
public sealed class SearchResultsViewModel(SearchResultsBrowser browser, ISearchXmlAnalyzer analyzer, TimeProvider? clock = null,
    FoundSearchViewModel? mutations = null)
    : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation navigation = new(), card = new(), tree = new();
    private bool closed;
    private bool writing;
    private int? operatorId;
    private long revision;
    private ReviewRequest? pending;
    private sealed record ReviewRequest(SearchNavigationNode Node, SavedQuerySnapshot Snapshot, SearchXmlAnalysis Analysis, int? Organization);
    private sealed record NavigationResult(SearchNavigationNode Node, SearchResultsContext? Context, FoundDocumentPage? Page,
        ReviewRequest? Review, string? Problem);
    /// <summary>Разрешённые корни владельцев передаются рабочим пространством; само создание не даёт права чтения.</summary>
    public IReadOnlyList<SearchNavigationNode> Roots { get; private set; } = [];
    /// <summary>Подтверждённый источник текущей ограниченной порции документов.</summary>
    public SearchResultsContext? ReadContext { get; private set; }
    /// <summary>Подтверждённый выделенный корень или запрос; ожидающая проверка не заменяет его.</summary>
    public SearchNavigationNode? Selected { get; private set; }
    /// <summary>Только одна порция метаданных документов, без визуальных контейнеров.</summary>
    public IReadOnlyList<FoundDocument> Documents { get; private set; } = [];
    /// <summary>Карточка, повторно проверенная относительно текущего источника.</summary>
    public DocumentDetails? Details { get; private set; }
    /// <summary>Текущее смещение результатов.</summary>
    public int Offset { get; private set; }
    /// <summary>Доступность следующей порции по опережающей проверке.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Навигация владеет местом асинхронного запроса.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Метаданные владеют отдельным местом запроса.</summary>
    public bool IsCardBusy { get; private set; }
    /// <summary>Принятое изменение состава «Найденные»; навигация рабочего пространства не может вытеснить или повторить его.</summary>
    public bool IsWriting => writing;
    /// <summary>Удаление доступно только в собственном сохранённом корне «Найденные»; совпадения сохранённых запросов не имеют удаляемой принадлежности.</summary>
    public bool CanRemove => !closed && !IsBusy && !writing && mutations?.CanSearch == true && mutations.SupportsRemoval &&
        ReadContext is FoundDocumentContext own && own.EmployeeId == operatorId;
    /// <summary>Безопасное состояние навигации или ошибки.</summary>
    public string Status { get; private set; } = "Выберите Найденные или сохранённый запрос.";
    /// <summary>Ошибки целостности не скрывают подходящие строки прежнего приложения.</summary>
    public string IntegrityError { get; private set; } = "";
    /// <summary>Ожидается явное подтверждение пропуска условий или поиска без ограничений для точного проверенного снимка.</summary>
    public bool NeedsConfirmation => pending is not null;
    /// <summary>Ограниченная диагностика условий для собственного окна подтверждения; содержит пользовательский текст и не предназначена для рабочих журналов.</summary>
    public string ReviewText { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Согласует явно видимых владельцев, сохраняя устойчивые корни и сбрасывая отозванное выделение.</summary>
    public void SetOwners(IReadOnlyList<FolderNode> workRoots)
    {
        if (closed) return;
        operatorId = workRoots.FirstOrDefault(x => x.IsRoot && x.CanCreate)?.Key.EmployeeId;
        var owners = workRoots.Where(x => x.IsRoot && x.CanManageWork).GroupBy(x => x.Key.EmployeeId).Select(x => x.First()).ToArray();
        if (Roots.Select(x => x.EmployeeId).SequenceEqual(owners.Select(x => x.Key.EmployeeId))) return;
        Roots = owners.Select(x => Roots.FirstOrDefault(r => r.EmployeeId == x.Key.EmployeeId) ??
            new SearchNavigationNode(x.Key.EmployeeId, x.CanCreate ? "Найденные" : "Найденные — " + x.Name)).ToArray();
        if (pending is { } review && Roots.All(x => x.EmployeeId != review.Node.EmployeeId)) Cancel();
        if (ReadContext is { } context && Roots.All(x => x.EmployeeId != context.EmployeeId))
        { Cancel(); ReadContext = null; Selected = null; Documents = []; HasMore = false; Offset = 0; IntegrityError = ""; }
        Changed();
    }

    /// <summary>Загружает только запрошенную порцию названий запросов; сохранённый XML читается отложенно.</summary>
    public Task ChildrenAsync(SearchNavigationNode root, int offset = 0)
    {
        if (closed || root.QueryId is not null || !Roots.Contains(root)) return Task.CompletedTask;
        return tree.RunAsync(token => browser.QueriesAsync(root.EmployeeId, new(offset), token),
            page => { if (Roots.Contains(root)) root.Apply(page, offset); Changed(); },
            _ => { Status = "Не удалось прочитать сохранённые запросы."; Changed(); }, _ => { });
    }
    /// <summary>Восстанавливает сохранённый узел по идентификатору после подтверждённого сохранения; хранится только найденная порция названий.</summary>
    public async Task<SearchNavigationNode?> LocateSavedNodeAsync(int employeeId, int id)
    {
        if (closed || Roots.FirstOrDefault(x => x.EmployeeId == employeeId) is not { } root) return null;
        SearchNavigationNode? found = null;
        await tree.RunAsync(async token =>
        {
            var offset = await browser.LocateQueryAsync(employeeId, id, token);
            return offset is null ? ((int Offset, SavedQueryPage Page)?)null : (Offset: offset.Value, Page: await browser.QueriesAsync(employeeId, new(offset.Value), token));
        }, result =>
        {
            if (result is null || !Roots.Contains(root)) return;
            root.Apply(result.Value.Page, result.Value.Offset); root.IsExpanded = true;
            found = root.Children.FirstOrDefault(x => x.QueryId == id); Changed();
        }, _ => { Status = "Не удалось найти сохранённый запрос. Обновите ветку Найденные."; Changed(); }, _ => { });
        return found;
    }

    /// <summary>Фиксирует исходный XML, однократно проверяет его с сегодняшней датой и читает без замены сохранённого раздела «Найденные».</summary>
    public Task SelectAsync(SearchNavigationNode node, int? organizationId = null)
    {
        if (closed || writing || node.IsPlaceholder || !Roots.Any(x => x.EmployeeId == node.EmployeeId)) return Task.CompletedTask;
        BeginNavigation();
        return navigation.RunAsync(async token =>
        {
            SearchResultsContext context;
            if (node.QueryId is { } id)
            {
                var snapshot = await browser.QueryAsync(node.EmployeeId, id, token);
                if (snapshot is null) return new NavigationResult(node, null, null, null, "Запрос удалён или недоступен.");
                var today = (clock ?? TimeProvider.System).GetLocalNow().Date;
                var analysis = await Task.Run(() => analyzer.Analyze(snapshot.Xml, today), token);
                if (!analysis.CanExecute) return new(node, null, null, null, analysis.EnvelopeProblem ?? "XML невалиден.");
                if (analysis.Review.Any(x => x.Problem is not null) || analysis.Criteria.Count == 0 ||
                    analysis.Criteria.All(x => x is ImageDistributionCriterion { Negated: true }))
                    return new(node, null, null, new(node, snapshot, analysis, organizationId), null);
                context = new SavedQueryDocumentContext(node.EmployeeId, snapshot, new(analysis.Criteria, FoundSearchMode.Replace), organizationId);
            }
            else context = new FoundDocumentContext(node.EmployeeId, organizationId);
            return new NavigationResult(node, context, await browser.DocumentsAsync(context, new(0, sort: Sort), token), null, null);
        }, ApplyNavigation, Failed, Busy);
    }

    /// <summary>Только это явное действие может пропустить проверенные неверные условия или выполнить сохранённый запрос без ограничений.</summary>
    public Task ConfirmAsync()
    {
        if (closed || pending is not { } request) return Task.CompletedTask;
        BeginNavigation();
        var context = new SavedQueryDocumentContext(request.Node.EmployeeId, request.Snapshot,
            new(request.Analysis.Criteria, FoundSearchMode.Replace, allowUnrestricted: request.Analysis.Criteria.Count == 0), request.Organization);
        return navigation.RunAsync(async token =>
        {
            var current = await browser.QueryAsync(context.EmployeeId, request.Snapshot.Id, token);
            if (current?.Xml != request.Snapshot.Xml) return new NavigationResult(request.Node, null, null, null, "Запрос изменился. Откройте его и подтвердите заново.");
            return new NavigationResult(request.Node, context, await browser.DocumentsAsync(context, new(0, sort: Sort), token), null, null);
        }, ApplyNavigation, Failed, Busy);
    }

    /// <summary>Отклоняет конкретную ожидающую проверку без изменения результатов.</summary>
    public void RejectReview() { pending = null; ReviewText = ""; Changed(); }

    /// <summary>Обновляет текущий состав и карточку без повторного толкования подтверждённого XML и сброса смещения результатов.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (closed || writing) return;
        if (mutations?.RequiresReconciliation == true) await mutations.RefreshAsync();
        if (!closed && !cancellationToken.IsCancellationRequested) await LoadPageAsync(Offset, true, cancellationToken);
    }
    /// <summary>Передаёт удаление текущей строки существующей ограниченной очереди изменений, затем читает фактический порядок источника.</summary>
    public async Task RemoveAsync(int documentId)
    {
        if (!CanRemove || ReadContext is not FoundDocumentContext context || Documents.All(x => x.DocumentId != documentId)) return;
        writing = true; navigation.Cancel(); card.Cancel(); Details = null; Changed();
        try
        {
            await mutations!.RemoveFromFoundAsync(context, documentId, browser);
            if (!closed)
            {
                await LoadPageAsync(Offset, false, default);
                Status = mutations.Status; Changed();
            }
        }
        finally { writing = false; Changed(); }
    }
    /// <summary>Листает только зафиксированный источник, очищая прежнюю карточку.</summary>
    public Task PageAsync(int direction)
    {
        if (closed || writing) return Task.CompletedTask;
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (direction < 0 && Offset == 0 || direction > 0 && !HasMore) return Task.CompletedTask;
        return LoadPageAsync(direction < 0 ? Math.Max(0, Offset - 100) : checked(Offset + 100), false, default);
    }

    /// <summary>Порядок всего источника для «Найденные», прямых и сохранённых запросов до разбиения поставщиком на порции.</summary>
    public DocumentSort Sort { get; private set; } = DocumentSort.Default;
    /// <summary>Подготавливает зафиксированный целевой стиль до выбора источника «Найденные» или запроса; вызывающий отменяет прежние чтения.</summary>
    public void ConfigureSort(DocumentSort sort) { ArgumentNullException.ThrowIfNull(sort); Sort = sort; }
    /// <summary>Отменяет устаревшие навигацию и карточку через существующее место запроса и загружает со смещения ноль.</summary>
    public Task SetSortAsync(DocumentSort sort)
    {
        ArgumentNullException.ThrowIfNull(sort);
        if (closed || writing || Sort.Equals(sort)) return Task.CompletedTask;
        Sort = sort; return LoadPageAsync(0, false, default);
    }

    /// <summary>Добавляет упорядоченные результаты, сохраняя текущую карточку и полномочия запроса.</summary>
    public Task LoadMoreAsync()
    {
        if (closed || writing || IsBusy || !HasMore || ReadContext is not { } context) return Task.CompletedTask;
        int next = checked(Offset + 100); var request = new PageRequest(next, sort: Sort); IsAppending = true;
        return navigation.RunAsync(async token =>
        {
            if (context is SavedQueryDocumentContext saved)
            {
                var current = await browser.QueryAsync(saved.EmployeeId, saved.Snapshot.Id, token);
                if (current?.Xml != saved.Snapshot.Xml) return (FoundDocumentPage?)null;
            }
            return await browser.DocumentsAsync(context, request, token);
        }, page =>
        {
            if (page is null)
            {
                BeginNavigation(); Documents = []; HasMore = false;
                Status = "Запрос изменился или недоступен. Откройте его заново.";
            }
            else
            {
                Documents = Documents.Concat(page.Items).DistinctBy(row => row.DocumentId).ToArray();
                Offset = next; HasMore = page.HasMore; ShowIntegrity(); Status = $"Документы: {Documents.Count}.";
            }
            Changed();
        }, _ => { Status = "Не удалось дочитать результаты. Повторите загрузку."; Changed(); },
            busy => { if (!busy) IsAppending = false; Busy(busy); });
    }
    /// <summary>Добавление не препятствует выделению уже видимого документа.</summary>
    public bool IsAppending { get; private set; }

    private Task LoadPageAsync(int offset, bool preserveCard, CancellationToken cancellationToken)
    {
        if (closed || ReadContext is not { } context) return Task.CompletedTask;
        int? selected = preserveCard ? Details?.DocumentId : null;
        BeginNavigation();
        return navigation.RunAsync(async token =>
        {
            // Изменившийся сохранённый запрос требует новой явной проверки без исполнения устаревших подтверждённых пропусков.
            if (context is SavedQueryDocumentContext saved)
            {
                var current = await browser.QueryAsync(saved.EmployeeId, saved.Snapshot.Id, token);
                if (current?.Xml != saved.Snapshot.Xml) return (Page: new FoundDocumentPage([], false), Card: (DocumentDetails?)null, Changed: true);
            }
            var page = await browser.DocumentsAsync(context, new(offset, sort: Sort), token);
            var details = selected is { } id && page.Items.Any(x => x.DocumentId == id) ? await browser.DetailsAsync(context, id, token) : null;
            return (Page: page, Card: details, Changed: false);
        }, value =>
        {
            Documents = value.Page.Items; HasMore = value.Page.HasMore; Offset = offset; Details = value.Card;
            ShowIntegrity(); Status = value.Changed ? "Запрос изменился или недоступен. Откройте его заново." : PageStatus();
            Changed();
        }, Failed, Busy, cancellationToken);
    }

    /// <summary>Загружает одну карточку текущей порции; повторно используемые выделения и поздние завершения не могут открыть другой документ.</summary>
    public Task SelectDocumentAsync(int id)
    {
        if (closed || writing || IsBusy && !IsAppending || ReadContext is not { } context || Documents.All(x => x.DocumentId != id)) return Task.CompletedTask;
        Details = null; long version = revision; Changed();
        return card.RunAsync(token => browser.DetailsAsync(context, id, token),
            result => { if (version == revision) { Details = result; Changed(); } }, Failed,
            busy => { IsCardBusy = busy; Changed(); });
    }
    /// <summary>Сбрасывает множественное или пустое выделение без отмены навигации.</summary>
    public void ClearDocumentSelection() { card.Cancel(); Details = null; Changed(); }
    /// <summary>Отменяет все чтения источника и ожидающее подтверждение перед выходом из рабочего пространства.</summary>
    public void Cancel() { revision++; navigation.Cancel(); tree.Cancel(); mutations?.Cancel(); ClearDocumentSelection(); RejectReview(); }
    private void BeginNavigation() { IsAppending = false; revision++; card.Cancel(); Details = null; pending = null; ReviewText = ""; }
    private void ApplyNavigation(NavigationResult result)
    {
        if (result.Problem is not null) { Status = result.Problem; Changed(); return; }
        if (result.Review is { } review)
        {
            pending = review;
            ReviewText = string.Join(Environment.NewLine, review.Analysis.Review.Select(x => $"{x.Position}. {x.Name}: {x.Problem ?? "рабочее условие"}"));
            Status = review.Analysis.Criteria.Count == 0 ? "Рабочих условий нет. Выполнить поиск БЕЗ ОГРАНИЧЕНИЙ среди доступных документов?" :
                review.Analysis.Review.Any(x => x.Problem is not null) ? "XML содержит нерабочие условия. Пропустить их и выполнить поиск?" : "Поиск только по отсутствию обработки может вернуть много документов. Выполнить?";
            Changed(); return;
        }
        if (result.Context is null || result.Page is null) return;
        if (Selected is { } old) old.IsSelected = false;
        Selected = result.Node; Selected.IsSelected = true; ReadContext = result.Context;
        Documents = result.Page.Items; HasMore = result.Page.HasMore; Offset = 0; ShowIntegrity(); Status = PageStatus(); Changed();
    }
    private string PageStatus() => Documents.Count == 0 ? "Найденных документов нет." : $"Документы: {Offset + 1}–{Offset + Documents.Count}.";
    private void ShowIntegrity()
    {
        var problems = new List<string>();
        void Add(string reason, IEnumerable<FoundDocument> rows)
        { var ids = rows.Select(x => x.DocumentId).ToArray(); if (ids.Length > 0) problems.Add(reason + ": " + string.Join(", ", ids.Take(20)) + (ids.Length > 20 ? " …" : "")); }
        Add("отсутствуют электронная форма и изображение", Documents.Where(x => x.ContentMissing));
        Add("подпись без электронной формы", Documents.Where(x => x.SignatureWithoutForm));
        IntegrityError = problems.Count == 0 ? "" : "Ошибка целостности БД: " + string.Join("; ", problems) + ". Документы сохранены в списке.";
    }
    private void Busy(bool value) { IsBusy = value; Changed(); }
    private void Failed(Exception error) { Details = null; Status = error is TimeoutException ? "Превышено время чтения результатов." : "Не удалось прочитать результаты. Обновите список."; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Дожидается всех принадлежащих ему запросов, предварительно делая позднее завершение поставщика недействительным.</summary>
    public async ValueTask DisposeAsync()
    { if (closed) return; closed = true; Cancel(); if (mutations is not null) await mutations.DisposeAsync(); await navigation.DisposeAsync(); await card.DisposeAsync(); await tree.DisposeAsync(); }
}
