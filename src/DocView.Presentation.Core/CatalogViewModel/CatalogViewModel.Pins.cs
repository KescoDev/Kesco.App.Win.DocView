using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Отложенная независимая навигация DocumentNode и закрепления в области владельца в той же ограниченной очереди каталога.</summary>
public sealed partial class CatalogViewModel
{
    private PinnedDocumentSettings? pins;
    private DocumentNodeContext? nodeContext;
    private DocumentNodeContext? pinnedSelectionTarget;
    /// <summary>Только разрешённые закреплённые корни; недоступные сохранённые идентификаторы не меняются в снимке настроек.</summary>
    public IReadOnlyList<CatalogDocumentNode> PinnedNodes { get; private set; } = [];
    /// <summary>Точный повторно проверенный контекст чтения общей поверхности изображения и сообщений.</summary>
    public DocumentReadContext? ReadContext => nodeContext ?? (DocumentReadContext?)(Preferences is { } prefs ? new CatalogDocumentContext(Path, prefs) : null);
    /// <summary>Навигация прямых связей независима от текущих фильтров организации и даты архива.</summary>
    public bool IsDocumentNode => nodeContext is not null;
    /// <summary>Видимая диагностика чтения; неверный CSV не подавляет разрешённые корни и постороннюю навигацию каталога.</summary>
    public string PinnedSettingsWarning { get; private set; } = "";
    /// <summary>Повреждённые настройки требуют диагностики; изменение закрепления не выполняет неявное исправление и инициализацию настроек.</summary>
    public bool CanChangePins => pins is not null && !pins.HasMalformedTokens && !RequiresReconciliation && !IsBusy && !closed;
    /// <summary>Загружает существующие закреплённые корни без открытия или группировки всего каталога и записи настроек.</summary>
    public Task LoadPinnedAsync() => Submit(false, ReloadPinsAsync);
    /// <summary>Очищает старую подсветку прямых узлов перед публикацией контекста каталога, корня или настроек в общем дереве.</summary>
    private void ClearPinnedSelection()
    { foreach (var item in PinnedNodes.SelectMany(x => x.Children.Prepend(x))) item.IsSelected = false; }
    private async Task ReloadPinsAsync(CancellationToken token)
    {
        var snapshot = await browser.PinnedAsync(token); token.ThrowIfCancellationRequested();
        var rows = snapshot is null ? [] : await browser.PinnedRowsAsync(snapshot, token); token.ThrowIfCancellationRequested();
        if (snapshot is not null && (rows.Count > snapshot.DocumentIds.Count || rows.Any(x => !snapshot.DocumentIds.Contains(x.DocumentId)) || rows.Select(x => x.DocumentId).Distinct().Count() != rows.Count))
            throw new InvalidDataException("Invalid pinned document rows.");
        pins = snapshot; PinnedSettingsWarning = snapshot?.HasMalformedTokens == true ? "Список закреплений содержит недопустимые коды. Доступные узлы показаны; изменение списка заблокировано." : "";
        // Сохраняем неизменённые идентификаторы корней, чтобы достоверное уведомление не могло
        // отсоединить раскрытие пользователя или повторно используемый контейнер дерева посреди команды.
        var previous = PinnedNodes.ToDictionary(x => x.DocumentId);
        PinnedNodes = rows.Select(x =>
        {
            string caption = DocumentCaptionFormatter.Standard(new(x.DocumentId, x.Title, x.TypeName, x.Number, x.DocumentDate, x.Description));
            if (previous.TryGetValue(x.DocumentId, out var old) && old.Caption == caption) return old;
            return new CatalogDocumentNode(x.DocumentId, caption) { IsExpanded = old?.IsExpanded == true };
        }).ToArray();
    }
    /// <summary>Загружает объединение корня или прямую группу оснований и результатов в общий ограниченный DocGrid.</summary>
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
    /// <summary>Читает наличие не более двух групп прямых связей; циклический граф не раскрывается рекурсивно.</summary>
    public Task ExpandPinnedAsync(CatalogDocumentNode node) => !node.IsRoot || node.IsPlaceholder || node.Loaded || !PinnedNodes.Contains(node)
        ? Task.CompletedTask : Submit(false, async token =>
    {
        if (!node.IsRoot || node.IsPlaceholder || node.Loaded || !PinnedNodes.Contains(node)) return;
        await ReadPinnedGroupsAsync(node, token); node.IsExpanded = true;
        if (pinnedSelectionTarget == new DocumentNodeContext(node.DocumentId)) await LoadNodePageAsync(pinnedSelectionTarget, 0, token);
    });
    /// <summary>Повторно проверяет только две конечные группы явно раскрытого или текущего корня; граф связанных документов не кэшируется.</summary>
    private async Task ReadPinnedGroupsAsync(CatalogDocumentNode node, CancellationToken token)
    {
        var bases = await browser.LinkedAsync(node.DocumentId, CatalogLinkDirection.Bases, new(0, 1), token); token.ThrowIfCancellationRequested();
        var results = await browser.LinkedAsync(node.DocumentId, CatalogLinkDirection.Results, new(0, 1), token); token.ThrowIfCancellationRequested();
        node.Apply(bases.Items.Count > 0, results.Items.Count > 0);
    }
    /// <summary>Явное добавление или удаление обновляет только зафиксированное поле закрепления; конфликтующие записи и записи с неизвестным исходом не повторяются.</summary>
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
