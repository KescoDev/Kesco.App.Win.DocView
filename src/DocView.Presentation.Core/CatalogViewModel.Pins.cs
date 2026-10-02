using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Lazy independent DocumentNode navigation and owner-scoped pins on the same bounded catalog queue.</summary>
public sealed partial class CatalogViewModel
{
    private PinnedDocumentSettings? pins;
    private DocumentNodeContext? nodeContext;
    private DocumentNodeContext? pinnedSelectionTarget;
    /// <summary>Only authorized pinned roots; unavailable stored identities remain untouched in the settings snapshot.</summary>
    public IReadOnlyList<CatalogDocumentNode> PinnedNodes { get; private set; } = [];
    /// <summary>Exact revalidated read context for the shared image/message surface.</summary>
    public DocumentReadContext? ReadContext => nodeContext ?? (DocumentReadContext?)(Preferences is { } prefs ? new CatalogDocumentContext(Path, prefs) : null);
    /// <summary>Direct-link navigation is independent of current archive organization/date filters.</summary>
    public bool IsDocumentNode => nodeContext is not null;
    /// <summary>Visible read diagnostic; bad CSV does not suppress authorized roots or unrelated catalog navigation.</summary>
    public string PinnedSettingsWarning { get; private set; } = "";
    /// <summary>Malformed settings require diagnosis; no implicit repair or settings initialization through a pin mutation.</summary>
    public bool CanChangePins => pins is not null && !pins.HasMalformedTokens && !RequiresReconciliation && !IsBusy && !closed;
    /// <summary>Loads existing pinned roots without opening/grouping the whole catalog or writing settings.</summary>
    public Task LoadPinnedAsync() => Submit(false, ReloadPinsAsync);
    /// <summary>Clears old direct-node highlights before a catalog/root/settings context is published to the shared tree.</summary>
    private void ClearPinnedSelection()
    { foreach (var item in PinnedNodes.SelectMany(x => x.Children.Prepend(x))) item.IsSelected = false; }
    private async Task ReloadPinsAsync(CancellationToken token)
    {
        var snapshot = await browser.PinnedAsync(token); token.ThrowIfCancellationRequested();
        var rows = snapshot is null ? [] : await browser.PinnedRowsAsync(snapshot, token); token.ThrowIfCancellationRequested();
        if (snapshot is not null && (rows.Count > snapshot.DocumentIds.Count || rows.Any(x => !snapshot.DocumentIds.Contains(x.DocumentId)) || rows.Select(x => x.DocumentId).Distinct().Count() != rows.Count))
            throw new InvalidDataException("Invalid pinned document rows.");
        pins = snapshot; PinnedSettingsWarning = snapshot?.HasMalformedTokens == true ? "Список закреплений содержит недопустимые коды. Доступные узлы показаны; изменение списка заблокировано." : "";
        // Keep unchanged root identities so an authoritative notification cannot
        // detach a user's expansion or a recycled tree container mid-command.
        var previous = PinnedNodes.ToDictionary(x => x.DocumentId);
        PinnedNodes = rows.Select(x =>
        {
            string caption = DocumentCaptionFormatter.Standard(new(x.DocumentId, x.Title, x.TypeName, x.Number, x.DocumentDate, x.Description));
            if (previous.TryGetValue(x.DocumentId, out var old) && old.Caption == caption) return old;
            return new CatalogDocumentNode(x.DocumentId, caption) { IsExpanded = old?.IsExpanded == true };
        }).ToArray();
    }
    /// <summary>Loads the root union or a direct Bases/Results group into the common bounded DocGrid.</summary>
    public Task SelectPinnedAsync(CatalogDocumentNode node)
    {
        if (node.IsPlaceholder || writing || closed) return Task.CompletedTask;
        pinnedSelectionTarget = new(node.DocumentId, node.Direction);
        return Submit(false, async token =>
        {
            if (!PinnedNodes.SelectMany(x => x.Children.Prepend(x)).Any(x => ReferenceEquals(x, node))) return;
            var target = new DocumentNodeContext(node.DocumentId, node.Direction); if (ReadContext is { } previous && previous != target) Remember(previous);
            await LoadNodePageAsync(target, 0, token);
        });
    }
    private async Task LoadNodePageAsync(DocumentNodeContext context, int offset, CancellationToken token)
    {
        var root = await browser.NodeDetailsAsync(context, context.RootDocumentId, token); token.ThrowIfCancellationRequested();
        var page = root is null ? new CatalogDocumentPage([], false) : await browser.LinkedAsync(context.RootDocumentId, context.Direction, new(offset, sort: Sort), token); token.ThrowIfCancellationRequested();
        nodeContext = context; Documents = page.Items; Offset = offset; HasMore = page.HasMore; Details = null; LinkedDocuments = []; confirmation = null;
        foreach (var item in PinnedNodes.SelectMany(x => x.Children.Prepend(x))) item.IsSelected = !item.IsPlaceholder && item.DocumentId == context.RootDocumentId && item.Direction == context.Direction;
        foreach (var item in Flatten(Roots)) item.IsSelected = false;
        Status = root is null ? "Закреплённый документ больше недоступен. Список настроек не изменён." : page.Items.Count == 0 ? "Нет связанных документов." : $"Связанные документы: {offset + 1}–{offset + page.Items.Count}.";
    }
    /// <summary>Reads presence of at most two direct relation groups; a cyclic graph is never expanded recursively.</summary>
    public Task ExpandPinnedAsync(CatalogDocumentNode node) => !node.IsRoot || node.IsPlaceholder || node.Loaded || !PinnedNodes.Contains(node)
        ? Task.CompletedTask : Submit(false, async token =>
    {
        if (!node.IsRoot || node.IsPlaceholder || node.Loaded || !PinnedNodes.Contains(node)) return;
        await ReadPinnedGroupsAsync(node, token); node.IsExpanded = true;
        if (pinnedSelectionTarget == new DocumentNodeContext(node.DocumentId)) await LoadNodePageAsync(pinnedSelectionTarget, 0, token);
    });
    /// <summary>Rechecks only the explicitly expanded/current root's two finite groups; no linked-document graph is cached.</summary>
    private async Task ReadPinnedGroupsAsync(CatalogDocumentNode node, CancellationToken token)
    {
        var bases = await browser.LinkedAsync(node.DocumentId, CatalogLinkDirection.Bases, new(0, 1), token); token.ThrowIfCancellationRequested();
        var results = await browser.LinkedAsync(node.DocumentId, CatalogLinkDirection.Results, new(0, 1), token); token.ThrowIfCancellationRequested();
        node.Apply(bases.Items.Count > 0, results.Items.Count > 0);
    }
    /// <summary>Explicit add/remove updates only the captured pinned field; conflicting or unknown writes are never replayed.</summary>
    public Task PinAsync(int documentId, bool present) => Submit(true, async token =>
    {
        if (RequiresReconciliation) return;
        if (pins is null) await ReloadPinsAsync(token);
        if (pins is null) { Status = "Сначала выберите архив и сохраните настройки."; return; }
        if (pins.HasMalformedTokens) { Status = PinnedSettingsWarning; return; }
        var expected = pins; var changed = expected.With(documentId, present);
        if (changed.Original == expected.Original) return;
        RequiresReconciliation = true; var receipt = await browser.SavePinnedAsync(changed, expected, token);
        if (receipt.Outcome != CatalogWriteOutcome.Completed) { RequiresReconciliation = false; Status = Describe(receipt.Outcome); return; }
        await ReloadPinsAsync(token); RequiresReconciliation = false;
        if (!present && nodeContext?.RootDocumentId == documentId) { nodeContext = null; Details = null; Documents = []; HasMore = false; Offset = 0; }
        Status = present ? "Документ закреплён в дереве." : "Документ удалён из дерева. Документы архива не удалены.";
    });
}
