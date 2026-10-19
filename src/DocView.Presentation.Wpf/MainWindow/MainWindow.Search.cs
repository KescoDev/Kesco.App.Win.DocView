using DocView.Presentation.Core;
using DocView.Application;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly SourceSearchWorkflow? searchWorkflow;
    private string lastSearchXml = SearchEntryDrafts.Empty;
    private bool searchActionBusy;
    private enum SavedNodeAction { Edit, Rename, Delete }
    /// <summary>Исходные действия узла Found; команды изменения требуют фактического владельца, независимо перепроверяемого хранилищем.</summary>
    private void AddSearchNodeActions(ContextMenu menu, SearchNavigationNode node)
    {
        if (node.IsPlaceholder) return;
        bool owner = OwnEmployeeId == node.EmployeeId;
        void Add(string caption, string id, Func<Task> action, bool enabled)
        {
            var item = new MenuItem { Header = caption, IsEnabled = enabled }; AutomationProperties.SetAutomationId(item, id);
            item.Click += async (_, _) => await RunAsync(action); menu.Items.Add(item);
        }
        if (node.QueryId is null)
        { Add("Найти…", "Found.Node.Search", OpenSearchAsync, owner && CanOpenSearch); Add("Найти по коду…", "Found.Node.FindId", OpenIdSearchAsync, owner && CanOpenSearch); return; }
        Add("Изменить запрос…", "Found.Node.Edit", () => ChangeSavedNodeAsync(node, SavedNodeAction.Edit), owner && CanOpenSearch);
        Add("Переименовать…", "Found.Node.Rename", () => ChangeSavedNodeAsync(node, SavedNodeAction.Rename), owner && CanOpenSearch);
        Add("Удалить запрос…", "Found.Node.Delete", () => ChangeSavedNodeAsync(node, SavedNodeAction.Delete), owner && CanOpenSearch);
    }
    /// <summary>Фиксирует снимок запроса текущего оператора и владеет редактором, переименованием, подтверждением и восстановительными чтениями.</summary>
    private async Task ChangeSavedNodeAsync(SearchNavigationNode node, SavedNodeAction action)
    {
        if (!CanOpenSearch || node.QueryId is not { } id || OwnEmployeeId != node.EmployeeId || workspace.Search is not { } navigation || searchFactory is null) return;
        searchActionBusy = true; var operation = searchFactory(); workViewModel = operation; operation.SetEditorOperator(node.EmployeeId); UpdateState();
        int? savedId = null; bool deleted = false;
        try
        {
            await operation.OpenSavedAsync(id); if (closing) return;
            if (operation.OpenedQuery is not { } snapshot) { await ShowSavedFailureAsync(operation.SavedStatus); return; }
            if (action == SavedNodeAction.Edit)
            {
                var view = searchWorkflow!.CreateEditor(this, node.EmployeeId, snapshot.Xml, controller: operation, savedEdit: true);
                workWindow = view; UpdateState(); await view.ShowAsync(); savedId = view.SavedQueryId;
            }
            else if (action == SavedNodeAction.Rename)
            {
                var view = new SearchQueryNameWindow(operation) { Owner = this }; workWindow = view; UpdateState();
                await view.ShowAsync(); savedId = view.SavedQueryId;
            }
            else
            {
                operation.RequestDeleteSaved();
                var view = new SearchDecisionWindow($"Удалить запрос «{snapshot.Name}»? Документы останутся.") { Owner = this };
                workWindow = view; UpdateState(); bool accepted = await view.AskAsync(); workWindow = null;
                if (closing || !accepted) return;
                await operation.ConfirmSavedChangeAsync(); deleted = operation.OpenedQuery is null && !operation.SavedRequiresReconciliation;
                if (!deleted) await ShowSavedFailureAsync(operation.SavedStatus);
            }
        }
        finally
        {
            await operation.DisposeAsync(); if (ReferenceEquals(workViewModel, operation)) workViewModel = null;
            workWindow = null; searchActionBusy = false; UpdateState();
        }
        if (closing) return;
        if (savedId is { } queryId)
        { var restored = await navigation.LocateSavedNodeAsync(node.EmployeeId, queryId); if (!closing && restored is not null) await SelectSearchNodeAsync(restored); }
        else if (deleted)
        {
            if (navigation.Roots.FirstOrDefault(x => x.EmployeeId == node.EmployeeId) is { } root) await navigation.ChildrenAsync(root);
            if (!closing) await workspace.ShowFoundAsync(node.EmployeeId);
        }
    }
    /// <summary>Показывает видимую ошибку и выбор восстановления; повтор выполняет только ограниченное чтение имени, а не изменение.</summary>
    private async Task ShowSavedFailureAsync(string failure)
    {
        if (closing) return;
        var view = new SearchDecisionWindow(failure + " Обновить список запросов?") { Owner = this }; workWindow = view; UpdateState();
        bool refresh = await view.AskAsync(); if (ReferenceEquals(workWindow, view)) workWindow = null;
        if (!closing && refresh && OwnEmployeeId is { } employeeId && workspace.Search is { } navigation && navigation.Roots.FirstOrDefault(x => x.EmployeeId == employeeId) is { } root)
            await navigation.ChildrenAsync(root, root.Offset);
    }
    /// <summary>Общий поиск сохраняет отделённый черновик при отмене и явном повторе нулевого результата.</summary>
    private Task OpenSearchAsync() => OpenSourceSearchAsync(lastSearchXml, remember: true);
    /// <summary>FindID использует отдельный исходный вход и не перезаписывает черновик общего поиска.</summary>
    private async Task OpenIdSearchAsync()
    {
        if (!CanOpenSearch) return;
        string xml = await searchWorkflow!.CreateIdDraftAsync();
        if (CanOpenSearch) await OpenSourceSearchAsync(xml, remember: false);
    }
    /// <summary>Владеет каждым исходным окном поиска и решения нулевого результата; результаты и сохранённые узлы возвращаются в общие дерево и таблицу.</summary>
    private async Task OpenSourceSearchAsync(string xml, bool remember)
    {
        if (!CanOpenSearch || OwnEmployeeId is not { } employeeId) return;
        while (!closing)
        {
            var view = searchWorkflow!.CreateEditor(this, employeeId, xml); workWindow = view; UpdateState();
            try { await view.ShowAsync(); }
            finally { if (ReferenceEquals(workWindow, view)) workWindow = null; UpdateState(); }
            xml = view.DraftXml; if (remember) lastSearchXml = xml;
            if (closing) return;
            if (view.SavedQueryId is { } queryId && workspace.Search is { } search)
            {
                var node = await search.LocateSavedNodeAsync(employeeId, queryId);
                if (!closing && node is not null) await SelectSearchNodeAsync(node);
                return;
            }
            if (view.SearchReceipt is not { } receipt) return;
            await workspace.ShowFoundAsync(employeeId); if (closing || receipt.Count != 0) return;
            var decision = new SearchDecisionWindow("Документы не найдены. Изменить запрос и повторить поиск?") { Owner = this };
            workWindow = decision; UpdateState(); bool retry;
            try { retry = await decision.AskAsync(); }
            finally { if (ReferenceEquals(workWindow, decision)) workWindow = null; UpdateState(); }
            if (closing || !retry) return;
        }
    }
    /// <summary>Владеет сроком предупреждения сохранённого запроса; навигация не даёт неявного согласия пропустить условия.</summary>
    private async Task SelectSearchNodeAsync(SearchNavigationNode node)
    {
        if (closing || catalogDialog is not null || workWindow is not null || workspace.Search is not { } search) return;
        await workspace.SelectAsync(node);
        if (closing || !search.NeedsConfirmation) return;
        var review = new SearchQueryReviewWindow(search) { Owner = this }; catalogDialog = review; UpdateState();
        bool accepted;
        try { accepted = await review.CompleteAsync(); }
        finally { if (ReferenceEquals(catalogDialog, review)) catalogDialog = null; UpdateState(); }
        if (closing) return;
        if (accepted) await workspace.ConfirmSearchAsync(); else search.RejectReview();
    }
}
