using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый элемент исходного MenuList, сохраняющий только одну порцию непосредственной группы и заполнитель раскрытия.</summary>
public sealed class DocumentLinkPopupNode : INotifyPropertyChanged
{
    private bool expanded;
    /// <summary>Зафиксированное направление, независимое от направления охватывающего закреплённого контекста документа.</summary>
    public CatalogLinkDirection Direction { get; }
    /// <summary>Null допустим только для корня оснований или результатов; идентификатор группы или листа поступает от поставщика.</summary>
    public DocumentLinkTreeItem? Item { get; }
    /// <summary>Подсказка незагруженного раскрытия никогда не становится запросом поставщика или командой документа.</summary>
    public bool IsPlaceholder { get; }
    /// <summary>Исходное название корня, группы или документа.</summary>
    public string Caption { get; }
    /// <summary>Устойчивый селектор интерфейса в области всплывающего окна; листья связей используют идентификаторы связей вместо названий.</summary>
    public string AutomationId => IsPlaceholder ? "Links.Placeholder" : $"Links.Node.{Direction}.{Item?.Key.Kind.ToString() ?? "Root"}.{Item?.Key.Id ?? 0}";
    /// <summary>Только сохранённая текущая порция непосредственных потомков.</summary>
    public ObservableCollection<DocumentLinkPopupNode> Children { get; } = [];
    /// <summary>Подтверждённое владение порцией не означает чтения всех потомков.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Текущая позиция порции непосредственных потомков.</summary>
    public int Offset { get; private set; }
    /// <summary>Доступность следующей явной порции по опережающей проверке.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Состояние раскрытия управляется независимо от WPF.</summary>
    public bool IsExpanded { get => expanded; set { if (expanded == value) return; expanded = value; PropertyChanged?.Invoke(this, new(nameof(IsExpanded))); } }
    internal DocumentLinkPopupNode(CatalogLinkDirection direction, DocumentLinkTreeItem? item = null, bool placeholder = false)
    {
        Direction = direction; Item = item; IsPlaceholder = placeholder; Caption = placeholder ? "Загрузка…" : item?.Document is { } doc ? DocumentCaptionFormatter.Full(doc) : item?.Caption ?? (direction == CatalogLinkDirection.Bases ? "Основания" : "Вытекающие");
        if (!placeholder && (item is null || item.HasChildren)) Children.Add(new(direction, placeholder: true));
    }
    /// <summary>Заменяет только подтверждённую порцию непосредственных потомков, освобождая прежнюю порцию с потомками.</summary>
    internal void Apply(DocumentLinkTreePage page, int offset)
    { Children.Clear(); foreach (var item in page.Items) Children.Add(new(Direction, item)); Loaded = true; Offset = offset; HasMore = page.HasMore; PropertyChanged?.Invoke(this, new(null)); }
    internal void Append(DocumentLinkTreePage page, int offset)
    {
        var keys = Children.Where(node=>!node.IsPlaceholder).Select(node=>node.Item!.Key).ToHashSet();
        foreach (var item in page.Items) if (keys.Add(item.Key)) Children.Add(new(Direction,item));
        Offset = offset; HasMore = page.HasMore; PropertyChanged?.Invoke(this,new(null));
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Одна ограниченная очередь чтения собственного окна связей прежнего приложения без зависимостей от БД и окон.</summary>
/// <remarks>One active and one replaceable pending read. Producers are popup load/expand/page actions;
/// the presentation-context consumer observes every failure/cancellation. New reads cancel stale work,
/// writes do not belong to this controller. Dismissal rejects new jobs and drains the consumer. Cached
/// group nodes are bounded to 2000; no recursion through linked documents. The View owns all returned Tasks.</remarks>
/// <param name="browser">Application read service; its adapters remain owned by composition.</param>
/// <param name="context">Captured source scope revalidated before revealing any relation.</param>
/// <param name="documentId">Source card identity; never changed by expanding a link group.</param>
/// <param name="preferences">Detached source grouping/sorting settings; defaults do not write settings.</param>
/// <param name="ownerToken">Optional embedding selection lifetime; cancels queued/current reads when the source card changes.
/// The owning surface must still await DisposeAsync before releasing adapters.</param>
public sealed class DocumentLinkPopupViewModel(CatalogBrowser browser, DocumentReadContext context, int documentId,
    DocumentLinkViewPreferences? preferences = null, CancellationToken ownerToken = default) : INotifyPropertyChanged, IAsyncDisposable
{
    private sealed record Job(long Version, Func<CancellationToken, Task> Action, TaskCompletionSource Completion);
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1) { SingleReader = false, SingleWriter = true });
    // An embedded chooser binds this lifetime to its selected card; standalone popups use their own close lifetime.
    private readonly CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(ownerToken);
    private readonly DocumentLinkViewPreferences settings = preferences ?? new();
    private CancellationTokenSource? active;
    private Task? consumer, disposal;
    private long revision;
    private bool closed;
    /// <summary>Исходный документ остаётся зафиксированным даже при смене выделения владельцем.</summary>
    public int DocumentId => documentId;
    /// <summary>Область доступа к исходному документу, повторно проверяемая для каждого чтения окна.</summary>
    public DocumentReadContext Context => context;
    /// <summary>Корни направлений сохраняются; первые успешные чтения скрывают отсутствующие направления.</summary>
    public IReadOnlyList<DocumentLinkPopupNode> Roots { get; private set; } = [];
    /// <summary>Текущее наблюдаемое чтение выполняется или ожидает.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Начальное чтение завершено без ошибки поставщика; ошибка не должна выглядеть отсутствием связей.</summary>
    public bool Initialized { get; private set; }
    /// <summary>Исходное окно допускает ручной обмен соседей только при сортировке по сохранённому порядку связей.</summary>
    public bool CanManualOrder => settings.Sort == 0;
    /// <summary>Преобразует только сохранённый непосредственный лист в точный идентификатор связи и группы.</summary>
    public DocumentLinkSelection? SelectionFor(DocumentLinkPopupNode node)
    {
        if (closed || node.Item is not { Key.Kind: DocumentLinkNodeKind.Document } item) return null;
        var parent = Flatten().FirstOrDefault(x => x.Children.Contains(node));
        return parent is null ? null : new(item.Key.Id, parent.Item?.Key);
    }
    /// <summary>Возвращает только соседний видимый узел того же уровня в исходном порядке; границы порций и заголовки групп не становятся соседями.</summary>
    public DocumentLinkSelection? NeighborFor(DocumentLinkPopupNode node, int delta)
    {
        if (!CanManualOrder || delta is not (-1 or 1) || SelectionFor(node) is null) return null;
        var parent = Flatten().First(x => x.Children.Contains(node)); int index = parent.Children.IndexOf(node) + delta;
        return index >= 0 && index < parent.Children.Count ? SelectionFor(parent.Children[index]) : null;
    }
    /// <summary>Безопасное состояние загрузки, пустого результата или ошибки окна.</summary>
    public string Status { get; private set; } = "Загрузка связей…";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Последовательно читает обе непосредственные порции направлений и публикует подтверждённую пару вместе.</summary>
    public Task LoadAsync() => Submit(async token =>
    {
        var bases = await browser.LinkTreeAsync(context, documentId, CatalogLinkDirection.Bases, null, settings, new(), token); token.ThrowIfCancellationRequested();
        var results = await browser.LinkTreeAsync(context, documentId, CatalogLinkDirection.Results, null, settings, new(), token); token.ThrowIfCancellationRequested();
        var roots = new List<DocumentLinkPopupNode>();
        foreach (var (direction, page) in new[] { (CatalogLinkDirection.Bases, bases), (CatalogLinkDirection.Results, results) })
            if (page.Items.Count > 0) { var root = new DocumentLinkPopupNode(direction); root.Apply(page, 0); root.IsExpanded = true; roots.Add(root); }
        Roots = roots; Initialized = true; Status = roots.Count == 0 ? "Связи не найдены." : "";
    });
    /// <summary>Загружает только раскрытую группу поля или типа; устаревшие отсоединённые узлы не могут отправлять запросы.</summary>
    public Task ExpandAsync(DocumentLinkPopupNode node) => node.Loaded ? Task.CompletedTask : PageAsync(node, 0);
    /// <summary>Следующую порцию могут запросить только раскрытые загруженные группы; свёрнутые ветви не вызывают чтений.</summary>
    public DocumentLinkPopupNode? IncrementalTarget => VisibleGroups(Roots).FirstOrDefault(node=>node.Loaded&&node.HasMore);
    /// <summary>Количество сохранённых узлов метаданных для остановки повторов без продвижения.</summary>
    public int LoadedNodeCount => Flatten().Count();
    private static IEnumerable<DocumentLinkPopupNode> VisibleGroups(IEnumerable<DocumentLinkPopupNode> nodes)
    {
        foreach (var node in nodes.Where(node=>node.IsExpanded&&!node.IsPlaceholder))
        { yield return node; foreach (var child in VisibleGroups(node.Children)) yield return child; }
    }
    /// <summary>Добавляет данные в одну раскрытую группу с имеющимися полномочиями чтения и конечным пределом узлов.</summary>
    public Task LoadMoreAsync()
    {
        if (closed || IsBusy || IncrementalTarget is not { } node) return Task.CompletedTask;
        return Submit(async token =>
        {
            if (!Flatten().Contains(node)) return;
            if (LoadedNodeCount + 100 > 2000) throw new InvalidOperationException("Link popup cache limit; show the document group in catalog.");
            int next = checked(node.Offset + 100);
            var page = await browser.LinkTreeAsync(context,documentId,node.Direction,node.Item?.Key,settings,new(next),token);
            token.ThrowIfCancellationRequested(); node.Append(page,next); Status = "";
        });
    }
    /// <summary>Заменяет одну непосредственную видимую порцию; продолжение явно запрашивается контекстным меню окна.</summary>
    public Task PageAsync(DocumentLinkPopupNode node, int offset) => Submit(async token =>
    {
        if (node.IsPlaceholder || node.Item is { HasChildren: false } || !Flatten().Contains(node)) return;
        if (Flatten().Take(2001).Count() - Descendants(node).Count() + 100 > 2000) throw new InvalidOperationException("Link popup cache limit.");
        var page = await browser.LinkTreeAsync(context, documentId, node.Direction, node.Item?.Key, settings, new(offset), token); token.ThrowIfCancellationRequested();
        node.Apply(page, offset); node.IsExpanded = true; Status = "";
    });
    private IEnumerable<DocumentLinkPopupNode> Flatten() => Roots.SelectMany(x => Descendants(x).Prepend(x));
    private static IEnumerable<DocumentLinkPopupNode> Descendants(DocumentLinkPopupNode node)
    { foreach (var child in node.Children) { yield return child; foreach (var descendant in Descendants(child)) yield return descendant; } }
    /// <summary>Принимает не более одного ожидающего действия, наблюдая вытесненные вызовы и отменяя активное чтение до постановки в очередь.</summary>
    private Task Submit(Func<CancellationToken, Task> action)
    {
        if (closed) return Task.CompletedTask; active?.Cancel(); long version = ++revision;
        if (queue.Reader.TryRead(out var skipped)) skipped.Completion.TrySetResult();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.Writer.TryWrite(new(version, action, completion))) throw new InvalidOperationException("Link popup queue invariant.");
        IsBusy = true; consumer ??= ConsumeAsync(); Changed(); return completion.Task;
    }
    /// <summary>Единственный потребитель контекста представления владеет каждым источником отмены и преобразует ошибки в безопасное видимое состояние.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            active = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            try { await job.Action(active.Token); }
            catch (OperationCanceledException) { if (job.Version == revision) Status = "Загрузка отменена."; }
            catch (Exception) { if (job.Version == revision) Status = "Не удалось загрузить связи. Повторите открытие списка."; }
            finally { active.Dispose(); active = null; if (!queue.Reader.TryPeek(out _)) IsBusy = false; Changed(); job.Completion.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отклоняет новые команды, делает чтения недействительными и ожидает единственного потребителя до освобождения служб владельцем.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= CloseAsync());
    /// <summary>Делает принятые чтения недействительными и ожидает их наблюдаемые Task до освобождения ресурсов времени жизни окна.</summary>
    private async Task CloseAsync() { closed = true; revision++; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
