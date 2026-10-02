using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One source storage tree node with a lazily loaded bounded sibling page.</summary>
public sealed class StoragePickerNode : INotifyPropertyChanged
{
    private bool expanded, selected;
    /// <summary>Directory observation; null belongs only to the invisible root or a loading placeholder.</summary>
    public StorageDirectoryEntry? Entry { get; }
    /// <summary>Owning parent, used to reject detached selections after paging.</summary>
    public StoragePickerNode? Parent { get; }
    /// <summary>Nonselectable lazy-expansion marker.</summary>
    public bool IsPlaceholder { get; }
    /// <summary>Visible caption; placeholder text never becomes a criterion value.</summary>
    public string Caption => Entry?.Caption ?? (IsPlaceholder ? "Загрузка…" : "Хранилища");
    /// <summary>One direct-child page, populated only after expansion or explicit route restoration.</summary>
    public ObservableCollection<StoragePickerNode> Children { get; } = [];
    /// <summary>True after a successful child-page read.</summary>
    public bool Loaded { get; internal set; }
    /// <summary>Current child-page offset.</summary>
    public int Offset { get; internal set; }
    /// <summary>Whether the directory reported more direct children.</summary>
    public bool HasMore { get; internal set; }
    /// <summary>Expansion state bound by the View; changing it alone does not access the directory.</summary>
    public bool IsExpanded { get => expanded; set { if (expanded == value) return; expanded = value; Changed(); } }
    /// <summary>Programmatic route restoration uses the same selection binding as a mouse action.</summary>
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

/// <summary>UI-neutral lazy SelectArchiveDialog with exact-ID restoration and bounded directory reads.</summary>
/// <remarks>One latest-operation slot serializes all reads and invalidates superseded outcomes. Caller owns/awaits
/// each task; callbacks capture its context. Restoration reads only route sibling pages under one 30-second
/// overall deadline. Close cancels and drains the slot. No XML, database writes or WPF resources are owned.</remarks>
public sealed class StoragePickerController(CatalogBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation load = new();
    /// <summary>Invisible root whose children form the visible directory.</summary>
    public StoragePickerNode Root { get; } = new(null, null);
    /// <summary>Currently attached selected node; never an automatically chosen fallback.</summary>
    public StoragePickerNode? Selected { get; private set; }
    /// <summary>One directory read/restoration is active.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Safe status for unavailable/corrupt directories.</summary>
    public string Status { get; private set; } = "Выберите хранилище.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Loads roots and optionally only the pages required to reveal an existing storage identity.</summary>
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

    /// <summary>Loads only a newly expanded node's direct children, rejecting detached or cyclic ancestors.</summary>
    public Task ExpandAsync(StoragePickerNode node) => node.Loaded || node.IsPlaceholder || !Attached(node)
        ? Task.CompletedTask : ReadAsync(node, 0);
    /// <summary>Replaces a captured parent's bounded child page; removed nodes lose selection, never change the parent XML.</summary>
    public Task PageAsync(StoragePickerNode parent, int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (!Attached(parent) || parent.IsPlaceholder || direction < 0 && parent.Offset == 0 || direction > 0 && !parent.HasMore) return Task.CompletedTask;
        return ReadAsync(parent, Math.Max(0, parent.Offset + direction * 100));
    }
    /// <summary>Records only a still-visible storage; selection is allowed during a load but confirmation waits for it.</summary>
    public void Select(StoragePickerNode? node)
    {
        if (node is not null && (node.Entry is null || !Attached(node))) return;
        if (ReferenceEquals(Selected, node)) return;
        if (Selected is { } old) old.IsSelected = false;
        Selected = node; if (node is not null) node.IsSelected = true; Changed();
    }
    /// <summary>Returns the actual selected observation and its server-reported child flag; parent nodes are valid choices.</summary>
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
