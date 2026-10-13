using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable source MenuList item, retaining only one direct group page and an expansion placeholder.</summary>
public sealed class DocumentLinkPopupNode : INotifyPropertyChanged
{
    private bool expanded;
    /// <summary>Captured direction, independent of the direction of an enclosing pinned document context.</summary>
    public CatalogLinkDirection Direction { get; }
    /// <summary>Null only for the Bases/Results root; group/leaf identity comes from the provider.</summary>
    public DocumentLinkTreeItem? Item { get; }
    /// <summary>An unloaded expansion hint never becomes a provider request or a document command.</summary>
    public bool IsPlaceholder { get; }
    /// <summary>Original root/group/document caption.</summary>
    public string Caption { get; }
    /// <summary>Stable popup-scoped UI selector; relation leaves use link IDs rather than captions.</summary>
    public string AutomationId => IsPlaceholder ? "Links.Placeholder" : $"Links.Node.{Direction}.{Item?.Key.Kind.ToString() ?? "Root"}.{Item?.Key.Id ?? 0}";
    /// <summary>Only the retained current direct page.</summary>
    public ObservableCollection<DocumentLinkPopupNode> Children { get; } = [];
    /// <summary>Confirmed page ownership, not a claim that all children have been read.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Current direct child page position.</summary>
    public int Offset { get; private set; }
    /// <summary>Look-ahead availability for another explicit page.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Expansion state controlled without depending on WPF.</summary>
    public bool IsExpanded { get => expanded; set { if (expanded == value) return; expanded = value; PropertyChanged?.Invoke(this, new(nameof(IsExpanded))); } }
    internal DocumentLinkPopupNode(CatalogLinkDirection direction, DocumentLinkTreeItem? item = null, bool placeholder = false)
    {
        Direction = direction; Item = item; IsPlaceholder = placeholder; Caption = placeholder ? "Загрузка…" : item?.Document is { } doc ? DocumentCaptionFormatter.Full(doc) : item?.Caption ?? (direction == CatalogLinkDirection.Bases ? "Основания" : "Вытекающие");
        if (!placeholder && (item is null || item.HasChildren)) Children.Add(new(direction, placeholder: true));
    }
    /// <summary>Replaces only the confirmed direct page, releasing the previous page and its descendants.</summary>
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

/// <summary>One bounded read queue for an owned legacy link popup, without database or window dependencies.</summary>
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
    /// <summary>Source document remains captured even if the owner changes its selection.</summary>
    public int DocumentId => documentId;
    /// <summary>Rechecked source access scope for every popup read.</summary>
    public DocumentReadContext Context => context;
    /// <summary>Direction roots are kept stable; initial successful reads hide absent directions.</summary>
    public IReadOnlyList<DocumentLinkPopupNode> Roots { get; private set; } = [];
    /// <summary>Current observed read is active or pending.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Initial read completed without a provider error; failure must not masquerade as no links.</summary>
    public bool Initialized { get; private set; }
    /// <summary>Source popup permits manual adjacent exchange only in persisted link-order sorting.</summary>
    public bool CanManualOrder => settings.Sort == 0;
    /// <summary>Translates only a currently retained direct leaf to its exact relation/group identity.</summary>
    public DocumentLinkSelection? SelectionFor(DocumentLinkPopupNode node)
    {
        if (closed || node.Item is not { Key.Kind: DocumentLinkNodeKind.Document } item) return null;
        var parent = Flatten().FirstOrDefault(x => x.Children.Contains(node));
        return parent is null ? null : new(item.Key.Id, parent.Item?.Key);
    }
    /// <summary>Returns only an adjacent visible sibling in source order; page boundaries and group headings never become neighbors.</summary>
    public DocumentLinkSelection? NeighborFor(DocumentLinkPopupNode node, int delta)
    {
        if (!CanManualOrder || delta is not (-1 or 1) || SelectionFor(node) is null) return null;
        var parent = Flatten().First(x => x.Children.Contains(node)); int index = parent.Children.IndexOf(node) + delta;
        return index >= 0 && index < parent.Children.Count ? SelectionFor(parent.Children[index]) : null;
    }
    /// <summary>Safe popup loading/empty/failure status.</summary>
    public string Status { get; private set; } = "Загрузка связей…";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Reads both direct direction pages serially and publishes the confirmed pair together.</summary>
    public Task LoadAsync() => Submit(async token =>
    {
        var bases = await browser.LinkTreeAsync(context, documentId, CatalogLinkDirection.Bases, null, settings, new(), token); token.ThrowIfCancellationRequested();
        var results = await browser.LinkTreeAsync(context, documentId, CatalogLinkDirection.Results, null, settings, new(), token); token.ThrowIfCancellationRequested();
        var roots = new List<DocumentLinkPopupNode>();
        foreach (var (direction, page) in new[] { (CatalogLinkDirection.Bases, bases), (CatalogLinkDirection.Results, results) })
            if (page.Items.Count > 0) { var root = new DocumentLinkPopupNode(direction); root.Apply(page, 0); root.IsExpanded = true; roots.Add(root); }
        Roots = roots; Initialized = true; Status = roots.Count == 0 ? "Связи не найдены." : "";
    });
    /// <summary>Loads only an expanded field/type group; stale detached nodes cannot issue new requests.</summary>
    public Task ExpandAsync(DocumentLinkPopupNode node) => node.Loaded ? Task.CompletedTask : PageAsync(node, 0);
    /// <summary>Only expanded loaded groups may request another portion; collapsed branches cause no reads.</summary>
    public DocumentLinkPopupNode? IncrementalTarget => VisibleGroups(Roots).FirstOrDefault(node=>node.Loaded&&node.HasMore);
    /// <summary>Number of retained metadata nodes, used to stop no-progress retry loops.</summary>
    public int LoadedNodeCount => Flatten().Count();
    private static IEnumerable<DocumentLinkPopupNode> VisibleGroups(IEnumerable<DocumentLinkPopupNode> nodes)
    {
        foreach (var node in nodes.Where(node=>node.IsExpanded&&!node.IsPlaceholder))
        { yield return node; foreach (var child in VisibleGroups(node.Children)) yield return child; }
    }
    /// <summary>Appends to one expanded group with the existing read authority and finite node bound.</summary>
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
    /// <summary>Replaces one direct viewport; a popup context menu requests continuation explicitly.</summary>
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
    /// <summary>Accepts at most one pending action, observing replaced callers and cancelling the active read before enqueueing.</summary>
    private Task Submit(Func<CancellationToken, Task> action)
    {
        if (closed) return Task.CompletedTask; active?.Cancel(); long version = ++revision;
        if (queue.Reader.TryRead(out var skipped)) skipped.Completion.TrySetResult();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.Writer.TryWrite(new(version, action, completion))) throw new InvalidOperationException("Link popup queue invariant.");
        IsBusy = true; consumer ??= ConsumeAsync(); Changed(); return completion.Task;
    }
    /// <summary>The only presentation-context consumer owns each cancellation source and turns failures into safe visible state.</summary>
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
    /// <summary>Rejects new commands, invalidates reads and awaits the only consumer before the owner disposes services.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= CloseAsync());
    /// <summary>Invalidates accepted reads and drains their observed Tasks before releasing popup lifetime resources.</summary>
    private async Task CloseAsync() { closed = true; revision++; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
