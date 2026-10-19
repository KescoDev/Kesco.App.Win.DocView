using DocView.Domain;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Восстанавливает активную область просмотра архива после достоверного обновления без изменения серверных фильтров.</summary>
public sealed partial class CatalogViewModel
{
    /// <summary>Повторно проверяет настройки, закрепления, маршрут и выбранные метаданные в существующем единственном потребителе.</summary>
    /// <remarks>Called by F5 and notification reconciliation. A changed settings snapshot discards old paths;
    /// unchanged settings retain the viewport and selected authorized card. No settings are initialized,
    /// no mutation is replayed, and cancellation prevents publication of late reads. The caller owns the Task.</remarks>
    public Task RefreshCurrentAsync(CancellationToken cancellationToken = default)
    {
        var captured = ReadContext; int offset = Offset; int? document = Details?.DocumentId;
        var ancestors = LoadedRoute(Path);
        return Submit(false, async ownedToken =>
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ownedToken, cancellationToken); var token = linked.Token;
            token.ThrowIfCancellationRequested();
            var session = await browser.SessionAsync(token); token.ThrowIfCancellationRequested();
            bool same = session?.Preferences == Preferences && session?.EmployeeId == EmployeeId;
            EmployeeId = session?.EmployeeId; Preferences = session?.Preferences; organizationCaption = session?.CurrentOrganizationCaption; confirmation = null;
            Documents = []; Details = null; LinkedDocuments = []; HasMore = false; Offset = 0; nodeContext = null; ClearPinnedSelection();
            await ReloadPinsAsync(token);
            Roots = session is null ? [] : [new(new(CatalogPath.Root, RootCaption, CatalogNodeKind.Type, Preferences is { } p && p.Order.Length > 0))];
            if (!same) back.Clear();
            if (session is null) { Status = "Текущий сотрудник не определён."; RequiresReconciliation = false; return; }
            if (Preferences is not { } prefs)
            { Status = "Выберите доступную организацию и сохраните настройки каталога."; Path = selectionTarget = CatalogPath.Root; RequiresReconciliation = false; return; }
            bool restored = false;
            if (captured is DocumentNodeContext pinned && PinnedNodes.FirstOrDefault(x => x.DocumentId == pinned.RootDocumentId) is { } pinnedRoot)
            {
                if (pinnedRoot.IsExpanded || pinned.Direction != CatalogLinkDirection.Both) await ReadPinnedGroupsAsync(pinnedRoot, token);
                pinnedSelectionTarget = pinned; await LoadNodePageAsync(pinned, offset, token);
                if (offset > 0 && Documents.Count == 0) await LoadNodePageAsync(pinned, 0, token);
                restored = true;
            }
            else if (same && captured is CatalogDocumentContext catalog)
            {
                IReadOnlyList<CatalogPath> route;
                bool missing = false;
                try { route = await browser.RouteAsync(catalog.Path, prefs, token); }
                catch (CatalogPathUnavailableException)
                {
                    missing = true; route = [CatalogPath.Root];
                    foreach (var ancestor in ancestors.Reverse().Skip(1))
                    {
                        try { route = await browser.RouteAsync(ancestor, prefs, token); break; }
                        catch (CatalogPathUnavailableException) { }
                    }
                }
                token.ThrowIfCancellationRequested();
                if (await RestoreRouteAsync(route, prefs, token))
                {
                    var target = route[^1]; selectionTarget = target; pinnedSelectionTarget = null;
                    await LoadPathAsync(target, missing ? 0 : offset, false, token);
                    if (offset > 0 && Documents.Count == 0) await LoadPathAsync(target, 0, false, token);
                    restored = !missing;
                    if (missing) Status = "Ветка больше не существует. Выбран ближайший доступный контекст.";
                }
            }
            else { selectionTarget = CatalogPath.Root; pinnedSelectionTarget = null; await LoadPathAsync(CatalogPath.Root, 0, false, token); }
            if (restored && document is { } id)
            {
                var details = nodeContext is { } node ? await browser.NodeDetailsAsync(node, id, token)
                    : await browser.DetailsAsync(id, Path, prefs, token);
                token.ThrowIfCancellationRequested(); Details = details;
                if (details is null) Status = "Выбранный документ больше недоступен в этом контексте.";
            }
            RequiresReconciliation = false;
            if (!same && captured is CatalogDocumentContext) Status = "Настройки каталога изменились. Выбран корень архива.";
        });
    }
    /// <summary>Фиксирует только загруженную цепочку предков до освобождения кэшей дерева обновлением; обход ограничен допустимым числом узлов контроллера.</summary>
    private IReadOnlyList<CatalogPath> LoadedRoute(CatalogPath target)
    {
        var pending = new Queue<(CatalogNavigationNode Node, IReadOnlyList<CatalogPath> Route)>();
        foreach (var root in Roots) pending.Enqueue((root, new[] { root.Item.Path }));
        var visited = new HashSet<CatalogNavigationNode>();
        while (pending.TryDequeue(out var next))
        {
            if (next.Node.IsPlaceholder || !visited.Add(next.Node)) continue;
            if (next.Node.Item.Path == target) return next.Route;
            foreach (var child in next.Node.Children) pending.Enqueue((child, next.Route.Append(child.Item.Path).ToArray()));
        }
        return [CatalogPath.Root, target];
    }
}
