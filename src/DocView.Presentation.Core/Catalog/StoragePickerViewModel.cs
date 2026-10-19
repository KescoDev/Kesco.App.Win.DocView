using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Один исходный узел дерева хранилищ с отложенно загружаемой ограниченной порцией узлов того же уровня.</summary>
public sealed class StoragePickerNode : INotifyPropertyChanged
{
    private bool expanded, selected;
    /// <summary>Наблюдение справочника; null допустим только для невидимого корня или заполнителя загрузки.</summary>
    public StorageDirectoryEntry? Entry { get; }
    /// <summary>Родитель-владелец для отклонения отсоединённого выделения после перелистывания.</summary>
    public StoragePickerNode? Parent { get; }
    /// <summary>Недоступный для выбора маркер отложенного раскрытия.</summary>
    public bool IsPlaceholder { get; }
    /// <summary>Видимое название; текст заполнителя не становится значением условия.</summary>
    public string Caption => Entry?.Caption ?? (IsPlaceholder ? "Загрузка…" : "Хранилища");
    /// <summary>Одна порция непосредственных потомков, заполняемая только при раскрытии или явном восстановлении маршрута.</summary>
    public ObservableCollection<StoragePickerNode> Children { get; } = [];
    /// <summary>Истина после успешного чтения порции потомков.</summary>
    public bool Loaded { get; internal set; }
    /// <summary>Текущее смещение порции потомков.</summary>
    public int Offset { get; internal set; }
    /// <summary>Признак дополнительных непосредственных потомков по данным справочника.</summary>
    public bool HasMore { get; internal set; }
    /// <summary>Состояние раскрытия с привязкой представления; само изменение не обращается к справочнику.</summary>
    public bool IsExpanded { get => expanded; set { if (expanded == value) return; expanded = value; Changed(); } }
    /// <summary>Программное восстановление маршрута использует ту же привязку выделения, что и действие мышью.</summary>
    public bool IsSelected { get => selected; set { if (selected == value) return; selected = value; Changed(); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    internal StoragePickerNode(StorageDirectoryEntry? entry, StoragePickerNode? parent, bool placeholder = false)
    {
        Entry = entry; Parent = parent; IsPlaceholder = placeholder;
        if (entry?.HasChildren == true && !placeholder) Children.Add(new(null, this, true));
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
}

/// <summary>Независимый от интерфейса SelectArchiveDialog с отложенной загрузкой, восстановлением точного идентификатора и ограниченными чтениями справочника.</summary>
/// <remarks>One latest-operation slot serializes all reads and invalidates superseded outcomes. Caller owns/awaits
/// each task; callbacks capture its context. Restoration reads only route sibling pages under one 30-second
/// overall deadline. Close cancels and drains the slot. No XML, database writes or WPF resources are owned.</remarks>
public sealed class StoragePickerViewModel(CatalogBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation load = new();
    /// <summary>Невидимый корень, потомки которого образуют видимый справочник.</summary>
    public StoragePickerNode Root { get; } = new(null, null);
    /// <summary>Текущий присоединённый выделенный узел без автоматической подстановки другого.</summary>
    public StoragePickerNode? Selected { get; private set; }
    /// <summary>Выполняется одно чтение или восстановление справочника.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Безопасное состояние недоступного или повреждённого справочника.</summary>
    public string Status { get; private set; } = "Выберите хранилище.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Загружает корни и при необходимости только порции для показа существующего идентификатора хранилища.</summary>
    public Task InitializeAsync(int? id) => load.RunAsync(async token =>
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var route = id is > 0 ? await browser.StorageRouteAsync(id.Value, deadline.Token) : [];
        var frames = new List<(int? Parent, int Offset, StorageDirectoryPage Page)>();
        if (route.Count == 0) frames.Add((null, 0, await browser.StorageChildrenAsync(null, new(0), deadline.Token)));
        else foreach (var step in route)
        {
            var page = await browser.StorageChildrenAsync(step.Entry.ParentId, new(step.SiblingOffset), deadline.Token);
            if (!page.Items.Any(x => x.Id == step.Entry.Id)) throw new InvalidDataException("Storage route changed while loading.");
            frames.Add((step.Entry.ParentId, step.SiblingOffset, page));
        }
        return (route, frames);
    }, result =>
    {
        Select(null); Replace(Root, result.frames[0].Page, result.frames[0].Offset);
        var parent = Root;
        for (int index = 0; index < result.route.Count; index++)
        {
            var node = parent.Children.Single(n => n.Entry?.Id == result.route[index].Entry.Id);
            if (index + 1 < result.frames.Count)
            { var frame = result.frames[index + 1]; Replace(node, frame.Page, frame.Offset); node.IsExpanded = true; }
            parent = node;
        }
        if (result.route.Count > 0) { Selected = parent; parent.IsSelected = true; }
        Status = id is > 0 && result.route.Count == 0 ? "Исходное хранилище недоступно. Оно не заменено другим." : "Выберите хранилище.";
        Changed();
    }, Failed, Busy);

    /// <summary>Загружает только непосредственных потомков только что раскрытого узла, отклоняя отсоединённых или циклических предков.</summary>
    public Task ExpandAsync(StoragePickerNode node) => node.Loaded || node.IsPlaceholder || !Attached(node)
        ? Task.CompletedTask : ReadAsync(node, 0);
    /// <summary>Заменяет ограниченную порцию потомков зафиксированного родителя; удалённые узлы теряют выделение и не меняют родительский XML.</summary>
    public Task PageAsync(StoragePickerNode parent, int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (!Attached(parent) || parent.IsPlaceholder || direction < 0 && parent.Offset == 0 || direction > 0 && !parent.HasMore) return Task.CompletedTask;
        return ReadAsync(parent, Math.Max(0, parent.Offset + direction * 100));
    }
    /// <summary>Запоминает только всё ещё видимое хранилище; выделение допускается при загрузке, но подтверждение ожидает её.</summary>
    public void Select(StoragePickerNode? node)
    {
        if (node is not null && (node.Entry is null || !Attached(node))) return;
        if (ReferenceEquals(Selected, node)) return;
        if (Selected is { } old) old.IsSelected = false;
        Selected = node; if (node is not null) node.IsSelected = true; Changed();
    }
    /// <summary>Возвращает фактическое выбранное наблюдение и серверный признак потомков; родительские узлы допустимы для выбора.</summary>
    public StorageDirectoryEntry Accept() => !IsBusy && Selected is { Entry: { } entry } node && Attached(node)
        ? entry : throw new InvalidOperationException("Выберите доступное хранилище.");
    private Task ReadAsync(StoragePickerNode parent, int offset)
    {
        var ancestors = new HashSet<int>(); var current = parent;
        while (current.Entry is { } entry)
        { if (!ancestors.Add(entry.Id) || ancestors.Count >= 128) { Status = "Повреждена иерархия хранилищ."; Changed(); return Task.CompletedTask; } current = current.Parent!; }
        return load.RunAsync(async token =>
        {
            var page = await browser.StorageChildrenAsync(parent.Entry?.Id, new(offset), token);
            if (page.Items.Any(x => ancestors.Contains(x.Id))) throw new InvalidDataException("Cyclic storage hierarchy.");
            return page;
        }, page => { if (!Attached(parent)) return; Replace(parent, page, offset); if (Selected is not null && !Attached(Selected)) Select(null); Status = "Выберите хранилище."; Changed(); }, Failed, Busy);
    }
    private static void Replace(StoragePickerNode node, StorageDirectoryPage page, int offset)
    {
        node.Children.Clear(); foreach (var entry in page.Items) node.Children.Add(new(entry, node));
        node.Offset = offset; node.HasMore = page.HasMore; node.Loaded = true;
    }
    private bool Attached(StoragePickerNode node)
    {
        int depth = 0;
        while (!ReferenceEquals(node, Root))
        { if (++depth > 128 || node.Parent is not { } parent || !parent.Children.Contains(node)) return false; node = parent; }
        return true;
    }
    private void Failed(Exception error) { Status = "Справочник хранилищ недоступен или его иерархия повреждена."; Changed(); }
    private void Busy(bool value) { IsBusy = value; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => load.DisposeAsync();
}
