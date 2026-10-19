using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Взаимодействие исходной формы выбора связи и подтверждения удаления; получает неизменяемые идентификаторы, а не SQL или объекты WPF.</summary>
public interface IDocumentLinkInteraction
{
    /// <summary>Подтверждает точные концы, направление и поле; отмена закрывает принадлежащий владельцу запрос.</summary>
    Task<bool> ConfirmCreateAsync(DocumentLinkReview review, CancellationToken token);
    /// <summary>Подтверждает удаление общей связи; всплывающее окно никогда не предлагает незаметное удаление полевой связи.</summary>
    Task<bool> ConfirmDeleteAsync(DocumentLinkSnapshot snapshot, CancellationToken token);
}

/// <summary>Исходная форма выбора документа только для чтения и неизменяемый выбор роли; оба взаимодействия не пишут в базу данных.</summary>
public interface IDocumentLinkCreationInteraction
{
    /// <summary>Возвращает зафиксированный источник повторно проверенного выбранного опорного документа или null при отмене.</summary>
    Task<DocumentLinkScope?> ChooseTargetAsync(DocumentLinkScope root, CancellationToken token);
    /// <summary>Выбирает исходную роль основания или результата для двух неизменяемых текущих исходных состояний.</summary>
    Task<CatalogLinkDirection?> ChooseDirectionAsync(DocumentPropertySnapshot root, DocumentPropertySnapshot target, CancellationToken token);
}

/// <summary>Точный выбор видимого листа с исходной группой поля или типа; подписи не являются идентификаторами.</summary>
public sealed record DocumentLinkSelection(int LinkId, DocumentLinkNodeKey? Group = null);

/// <summary>Жизненный цикл команд связей, независимый от отдельной области дерева только для чтения, загружаемой по требованию.</summary>
public enum DocumentLinkEditorState
{
    /// <summary>Связь не выбрана; создание может начаться с предложения разрешённой внешней формы выбора.</summary>
    Idle,
    /// <summary>Загружается одна точно выбранная связь.</summary>
    Loading,
    /// <summary>Текущая связь может использоваться для удаления и изменения порядка после свежих серверных проверок.</summary>
    Viewing,
    /// <summary>Открыто неизменяемое подтверждение создания или удаления.</summary>
    Confirming,
    /// <summary>Выполняется одна условная запись.</summary>
    Writing,
    /// <summary>Зафиксированные сведения изменились; требуется явный повторный выбор или проверка.</summary>
    Conflict,
    /// <summary>Изменение могло быть зафиксировано; перед новым созданием, удалением или изменением порядка требуется согласование состояния.</summary>
    Uncertain,
    /// <summary>Полномочия текущей карточки или связи недоступны.</summary>
    Unavailable,
    /// <summary>Владелец дождался всех задач и освободил подписки.</summary>
    Closed
}

/// <summary>Переносимые команды исходной формы выбора связей и сгруппированного всплывающего окна с исключительным доступом к общей истории.</summary>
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
    /// <summary>Зафиксированные исходная карточка и полномочия для каждой команды.</summary>
    public DocumentLinkScope Scope { get; }
    /// <summary>Точная текущая выбранная связь; после await никогда не определяется по индексу строки.</summary>
    public DocumentLinkSnapshot? Selected { get; private set; }
    /// <summary>Фактическое последнее подтверждение записи, зарегистрированное до любого отменяемого обновления.</summary>
    public DocumentLinkReceipt? LastReceipt { get; private set; }
    /// <summary>Состояние управляет доступностью команд без WPF CommandManager и периодического опроса.</summary>
    public DocumentLinkEditorState State { get; private set; }
    /// <summary>Безопасное видимое состояние операции; скрытые метаданные циклов не включаются.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Владеющее дерево или представление должно обновиться после любой попытки записи, включая неопределённые результаты.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>Один выбор, подтверждение или запись владеет состоянием этой панели.</summary>
    public bool IsBusy => State is DocumentLinkEditorState.Loading or DocumentLinkEditorState.Confirming or DocumentLinkEditorState.Writing;
    /// <summary>Параметр содержит точные идентификатор и группу листа; явный выбор также согласует прежнее неопределённое состояние.</summary>
    public AsyncUiCommand SelectCommand { get; }
    /// <summary>Параметр содержит полное зафиксированное предложение формы выбора с той же корневой областью.</summary>
    public AsyncUiCommand AddCommand { get; }
    /// <summary>Удаляет только точную общую связь Selected после подтверждения.</summary>
    public AsyncUiCommand DeleteCommand { get; }
    /// <summary>Параметр содержит неизменяемые идентификатор и группу видимого соседа из раздела соседних элементов, отсортированного по исходному порядку.</summary>
    public AsyncUiCommand SwapCommand { get; }
    /// <summary>Выполняет выбор только для чтения и определение исходных ролей до обычного добавления со свежими защитными проверками.</summary>
    public AsyncUiCommand CreateCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Создаёт команды без ввода-вывода; открывающий код фиксирует область, а View преобразует ввод исходного листа или формы выбора.</summary>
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
    /// <summary>Фиксирует намерение, резервирует общую историю и выполняет ровно одно условное действие после необходимого подтверждения.</summary>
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
    /// <summary>Останавливает команды подтверждения и ввода-вывода и ожидает их завершения до освобождения владеющего окна выбора или всплывающего окна.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; history.PropertyChanged -= HistoryChanged; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask())); State = DocumentLinkEditorState.Closed; PropertyChanged = null; }
}
