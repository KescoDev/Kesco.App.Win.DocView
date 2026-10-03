using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Source link picker/delete confirmation interaction; it receives frozen identities, never SQL or WPF objects.</summary>
public interface IDocumentLinkInteraction
{
    /// <summary>Confirms exact endpoints/direction/field; cancellation dismisses the owned prompt.</summary>
    Task<bool> ConfirmCreateAsync(DocumentLinkReview review, CancellationToken token);
    /// <summary>Confirms deletion of a general link; field deletion is never silently offered by the popup.</summary>
    Task<bool> ConfirmDeleteAsync(DocumentLinkSnapshot snapshot, CancellationToken token);
}

/// <summary>Read-only source document picker and frozen role chooser; neither interaction performs a database write.</summary>
public interface IDocumentLinkCreationInteraction
{
    /// <summary>Returns the revalidated selected anchor's captured origin or null on cancel.</summary>
    Task<DocumentLinkScope?> ChooseTargetAsync(DocumentLinkScope root, CancellationToken token);
    /// <summary>Selects source basis/result role for the two immutable current baselines.</summary>
    Task<CatalogLinkDirection?> ChooseDirectionAsync(DocumentPropertySnapshot root, DocumentPropertySnapshot target, CancellationToken token);
}

/// <summary>Exact visible leaf selection with its source field/type group; captions are not identities.</summary>
public sealed record DocumentLinkSelection(int LinkId, DocumentLinkNodeKey? Group = null);

/// <summary>Lifecycle of link commands, independent of the separate lazy read-only tree viewport.</summary>
public enum DocumentLinkEditorState
{
    /// <summary>No relation is selected; creation may start from an authorized external picker proposal.</summary>
    Idle,
    /// <summary>One exact selected relation is loading.</summary>
    Loading,
    /// <summary>Current relation can drive delete/order commands subject to fresh server checks.</summary>
    Viewing,
    /// <summary>A frozen create/delete confirmation is open.</summary>
    Confirming,
    /// <summary>One conditional write is active.</summary>
    Writing,
    /// <summary>Captured facts changed; explicit reselection/review is required.</summary>
    Conflict,
    /// <summary>The mutation may have committed; reconcile before creating/deleting/reordering again.</summary>
    Uncertain,
    /// <summary>Current card/relation authority is unavailable.</summary>
    Unavailable,
    /// <summary>Owner drained all tasks and released subscriptions.</summary>
    Closed
}

/// <summary>B11 portable commands for the source link picker and grouped popup, with shared-history exclusion.</summary>
/// <remarks>Scope never follows selection implicitly. The separate DocumentLinkPopupViewModel owns bounded lazy tree reads;
/// this owner accepts only frozen proposal/leaf/neighbor identities, rechecks them and records actual receipts before
/// signalling refresh. No UI controls, graph implementation, timers, coordinate actions, retries or arbitrary-ID deletion.
/// Owner invokes commands on its presentation context and awaits disposal before releasing windows/adapters.</remarks>
public sealed class DocumentLinksViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentLinkService service;
    private readonly IDocumentLinkInteraction interaction;
    private readonly WorkHistoryViewModel history;
    private readonly AsyncUiCommand[] commands;
    private Task? disposal;
    private bool stopping;
    private bool commandCommitted;
    /// <summary>Captured source card and authority for every command.</summary>
    public DocumentLinkScope Scope { get; }
    /// <summary>Exact currently selected relation; never resolved from a row index after an await.</summary>
    public DocumentLinkSnapshot? Selected { get; private set; }
    /// <summary>Actual last write receipt, registered before any cancellable refresh.</summary>
    public DocumentLinkReceipt? LastReceipt { get; private set; }
    /// <summary>State drives command availability without WPF CommandManager or periodic requery.</summary>
    public DocumentLinkEditorState State { get; private set; }
    /// <summary>Safe user-visible operation status; no hidden cycle metadata is included.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Owning tree/view must refresh after any attempted write, including uncertain outcomes.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>One selection/confirmation/write owns this panel's state.</summary>
    public bool IsBusy => State is DocumentLinkEditorState.Loading or DocumentLinkEditorState.Confirming or DocumentLinkEditorState.Writing;
    /// <summary>Parameter is a leaf's exact ID/group; explicit selection also reconciles previous uncertain state.</summary>
    public AsyncUiCommand SelectCommand { get; }
    /// <summary>Parameter is a complete captured picker proposal with the same root scope.</summary>
    public AsyncUiCommand AddCommand { get; }
    /// <summary>Deletes only Selected's exact general relation after confirmation.</summary>
    public AsyncUiCommand DeleteCommand { get; }
    /// <summary>Parameter is the frozen visible neighbor ID/group from a source order-sorted sibling section.</summary>
    public AsyncUiCommand SwapCommand { get; }
    /// <summary>Runs read-only selection and source roles before the normal fresh guarded add workflow.</summary>
    public AsyncUiCommand CreateCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Creates commands without I/O; the opener captures scope and the View translates source leaf/picker input.</summary>
    public DocumentLinksViewModel(DocumentLinkService service, IDocumentLinkInteraction interaction,
        WorkHistoryViewModel history, DocumentLinkScope scope, ILogger<DocumentLinksViewModel> logger,
        IDocumentLinkCreationInteraction? creation = null)
    {
        DocumentLinkRules.Validate(scope); this.service = service; this.interaction = interaction; this.history = history; Scope = scope;
        SelectCommand = new(async (parameter, token) =>
        {
            var selection = (DocumentLinkSelection)parameter!; State = DocumentLinkEditorState.Loading; Selected = null; Changed();
            try
            {
                Selected = await service.ReadAsync(Scope, selection.LinkId, token, selection.Group); token.ThrowIfCancellationRequested();
                State = Selected is null ? DocumentLinkEditorState.Unavailable : DocumentLinkEditorState.Viewing;
                Status = Selected is null ? "Связь или права недоступны." : "";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { State = DocumentLinkEditorState.Idle; Status = "Выбор связи отменён."; }
            finally { Changed(); }
        }, logger, parameter => !stopping && !IsBusy && parameter is DocumentLinkSelection { LinkId: > 0 }, ReadFailed);
        AddCommand = new((parameter, token) => MutateAsync((DocumentLinkProposal)parameter!, null, false, token), logger,
            parameter => CanMutate && parameter is DocumentLinkProposal proposal && proposal.Root == Scope, WriteFailed);
        DeleteCommand = new((_, token) => MutateAsync(null, null, true, token), logger,
            _ => CanMutate && Selected is not null && DocumentLinkRules.CanDelete(Selected), WriteFailed);
        SwapCommand = new((parameter, token) => MutateAsync(null, (DocumentLinkSelection)parameter!, false, token), logger,
            parameter => CanMutate && Selected is not null && parameter is DocumentLinkSelection other && other.LinkId != Selected.Relation.Id && other.Group == Selected.Group, WriteFailed);
        CreateCommand = new(async (_, token) =>
        {
            var previous = Selected; NeedsRefresh = false; commandCommitted = false; State = DocumentLinkEditorState.Confirming; Changed();
            try
            {
                var target = await creation!.ChooseTargetAsync(Scope, token); token.ThrowIfCancellationRequested();
                if (target is null) { Return(previous, "Выбор документа отменён."); return; }
                var roleReview = await service.ReviewAsync(new(Scope, target, CatalogLinkDirection.Results), token);
                if (roleReview is null) { Unavailable(); return; }
                var direction = await creation.ChooseDirectionAsync(roleReview.Root, roleReview.Target, token); token.ThrowIfCancellationRequested();
                if (direction is null) { Return(previous, "Создание связи отменено."); return; }
                await MutateAsync(new(Scope, target, direction.Value), null, false, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { if (!NeedsRefresh) Return(previous, "Создание связи отменено."); }
            finally { if (State == DocumentLinkEditorState.Confirming) Return(previous, "Создание связи не завершено."); Changed(); }
        }, logger, _ => creation is not null && CanMutate, WriteFailed);
        commands = [SelectCommand, AddCommand, DeleteCommand, SwapCommand, CreateCommand]; history.PropertyChanged += HistoryChanged;
    }

    private bool CanMutate => !stopping && !IsBusy && State is DocumentLinkEditorState.Idle or DocumentLinkEditorState.Viewing && !history.IsBusy && !history.IsUncertain;
    /// <summary>Captures intent, reserves shared history and executes exactly one conditional action after required confirmation.</summary>
    private async Task MutateAsync(DocumentLinkProposal? proposal, DocumentLinkSelection? neighbor, bool delete, CancellationToken token)
    {
        using var reservation = history.TryBeginDocumentAction(); if (reservation is null) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, reservation.Token); token = linked.Token;
        var selected = Selected; bool attempted = false; commandCommitted = false; NeedsRefresh = false;
        State = DocumentLinkEditorState.Confirming; Changed();
        try
        {
            DocumentLinkReview? review = null; DocumentLinkSnapshot? other = null;
            if (proposal is not null)
            {
                review = await service.ReviewAsync(proposal, token); token.ThrowIfCancellationRequested();
                if (review is null) { Unavailable(); return; }
                if (review.Check != DocumentLinkCheck.Available) { State = selected is null ? DocumentLinkEditorState.Idle : DocumentLinkEditorState.Viewing; Status = CheckMessage(review.Check); return; }
                if (!await interaction.ConfirmCreateAsync(review, token)) { Return(selected, "Создание связи отменено."); return; }
            }
            else if (delete)
            {
                if (selected is null || !await interaction.ConfirmDeleteAsync(selected, token)) { Return(selected, "Удаление связи отменено."); return; }
            }
            else
            {
                other = await service.ReadAsync(Scope, neighbor!.LinkId, token, neighbor.Group);
                if (selected is null || other is null || !DocumentLinkRules.CanSwap(selected, other)) { State = DocumentLinkEditorState.Conflict; Status = "Выбранные связи или группа изменились. Обновите список."; return; }
            }
            token.ThrowIfCancellationRequested(); State = DocumentLinkEditorState.Writing; attempted = true; NeedsRefresh = true; Changed();
            var receipt = proposal is not null ? await service.AddAsync(review!, token) : delete ?
                await service.DeleteAsync(selected!, token) : await service.SwapAsync(selected!, other!, token);
            LastReceipt = receipt;
            switch (receipt.Outcome)
            {
                case DocumentLinkOutcome.Committed:
                    commandCommitted = true; reservation.RecordLinks(Scope, receipt, proposal, selected?.Group);
                    Selected = null; State = DocumentLinkEditorState.Idle;
                    Status = proposal is not null ? "Связь создана." : delete ? "Связь удалена." : "Порядок связей изменён."; break;
                case DocumentLinkOutcome.Unchanged: Return(selected, "Изменений нет."); break;
                case DocumentLinkOutcome.Conflict: State = DocumentLinkEditorState.Conflict; Status = "Документы или связь изменились. Обновите список перед повторным действием."; break;
                case DocumentLinkOutcome.Denied: Unavailable(); break;
                case DocumentLinkOutcome.Obstructed: Return(selected, CheckMessage(receipt.Check)); break;
                default: throw new InvalidDataException("Unknown relation outcome.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { if (attempted) reservation.MarkUncertain(); State = attempted ? DocumentLinkEditorState.Uncertain : selected is null ? DocumentLinkEditorState.Idle : DocumentLinkEditorState.Viewing; Status = attempted ? "Результат изменения связи требует проверки." : "Изменение связи отменено."; }
        catch (DocumentLinkException error)
        { if (error.MayHaveCommitted) reservation.MarkUncertain(); State = error.MayHaveCommitted ? DocumentLinkEditorState.Uncertain : selected is null ? DocumentLinkEditorState.Idle : DocumentLinkEditorState.Viewing; Status = error.MayHaveCommitted ? "Результат изменения связи требует проверки." : "Не удалось изменить связь."; }
        catch { if (attempted && !commandCommitted) { reservation.MarkUncertain(); State = DocumentLinkEditorState.Uncertain; } throw; }
        finally { Changed(); }
    }
    private void Return(DocumentLinkSnapshot? selected, string status) { State = selected is null ? DocumentLinkEditorState.Idle : DocumentLinkEditorState.Viewing; Status = status; }
    private void Unavailable() { Selected = null; State = DocumentLinkEditorState.Unavailable; Status = "Документ, связь или права недоступны."; }
    private static string CheckMessage(DocumentLinkCheck check) => check switch
    {
        DocumentLinkCheck.Duplicate => "Такая связь уже существует.",
        DocumentLinkCheck.Reverse => "Уже существует обратная связь.",
        DocumentLinkCheck.Cycle => "Связь создаст цикл через другие документы.",
        DocumentLinkCheck.TooComplex => "Граф связей превышает предел полной проверки. Связь не создана.",
        DocumentLinkCheck.Self => "Нельзя связать документ с самим собой.",
        DocumentLinkCheck.DateOrder => "Дата основания позже даты вытекающего документа. Выберите другую роль.",
        _ => "Создание связи недоступно."
    };
    private void ReadFailed() { if (!stopping) { Selected = null; State = DocumentLinkEditorState.Idle; Status = "Не удалось загрузить выбранную связь."; Changed(); } }
    private void WriteFailed()
    {
        if (!stopping)
        {
            if (State != DocumentLinkEditorState.Uncertain) State = commandCommitted ? DocumentLinkEditorState.Idle : DocumentLinkEditorState.Conflict;
            Status = commandCommitted ? "Изменение связи записано. Проверьте отображение и историю." : "Не удалось завершить изменение связи. Обновите список."; Changed();
        }
    }
    private void HistoryChanged(object? sender, PropertyChangedEventArgs args) { if (!stopping) foreach (var command in commands) command.NotifyCanExecuteChanged(); }
    private void Changed() { if (!stopping) { PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged(); } }
    /// <summary>Stops confirmation/I/O commands and drains them before releasing the owning popup/picker window.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; history.PropertyChanged -= HistoryChanged; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask())); State = DocumentLinkEditorState.Closed; PropertyChanged = null; }
}
