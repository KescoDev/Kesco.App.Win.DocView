using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Граница адаптации к настоящей проверке сохранения и изменений редактора документа; false отменяет подписание без записи.</summary>
public interface ISignatureDocumentPreparation
{
    /// <summary>Выполняет требуемое фактическое сохранение или отменяет действие; не должен представлять несохранённое содержимое как записанное.</summary>
    Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token);
}

/// <summary>Зафиксированный выбор удаления; подтверждение финансовых строк явно сообщает, что история не сможет отменить их удаление.</summary>
public sealed record DocumentSignatureRemovalChoice(bool Confirmed, bool RemoveConfirmationTransactions);

/// <summary>Независимые взаимодействия выбора подписанта, удаления и сообщения; каждая реализация владеет своим окном и закрывает его при отмене.</summary>
public interface IDocumentSignatureInteraction
{
    /// <summary>Выбирает сотрудника, от имени которого ставится подпись, и исходные варианты отправки или удаления для неизменяемой проверки; null означает отмену.</summary>
    Task<DocumentSignatureIntent?> ChooseAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureKind kind, CancellationToken token);
    /// <summary>Подтверждает удаление чужой или окончательной финансовой подписи без неявного выбора удаления транзакции.</summary>
    Task<DocumentSignatureRemovalChoice> ConfirmRemoveAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureRow row, CancellationToken token);
    /// <summary>Открывает обычный явный редактор получателей после записи; закрытие не отменяет и не повторяет подпись.</summary>
    Task OpenMessageAsync(int documentId, string text, CancellationToken token);
}

/// <summary>Состояние панели подписей; подтверждённая подпись отделена от ошибок и отмен последующих действий.</summary>
public enum DocumentSignatureEditorState
{
    /// <summary>Разрешённый снимок содержимого ещё не загружен.</summary>
    Empty,
    /// <summary>Выполняется одно чтение.</summary>
    Loading,
    /// <summary>Отображаются текущие строки и доступные действия.</summary>
    Viewing,
    /// <summary>Выполняется фактическая проверка сохранения и изменений документа.</summary>
    Preparing,
    /// <summary>Ожидается выбор подписанта или подтверждение удаления финансовой либо чужой подписи.</summary>
    Confirming,
    /// <summary>Выполняется одна условная запись подписи.</summary>
    Writing,
    /// <summary>Подпись записана; выполняются отдельно наблюдаемые последующие чтение, рабочие действия или сообщение.</summary>
    Followups,
    /// <summary>Данные проверки изменились; требуется явная повторная загрузка.</summary>
    Conflict,
    /// <summary>Запись подписи могла завершиться; повтор запрещён до сверки результата.</summary>
    Uncertain,
    /// <summary>Подпись записана, но последующие действия завершены не полностью; повторять подпись ради них запрещено.</summary>
    FollowupsIncomplete,
    /// <summary>Зафиксированные полномочия на содержимое или документ недоступны.</summary>
    Unavailable,
    /// <summary>Владелец дождался команд и освободил подписки.</summary>
    Closed
}

/// <summary>Независимый владелец строк подписей точного содержимого, выбора источника и упорядоченной регистрации истории после записи.</summary>
/// <remarks>Created per captured form/image identity; owner disposes it when selection changes. Called on presentation
/// context; one shared-history reservation excludes undo/redo and overlapping document mutations. Every prompt/I/O task
/// is observed and cancellable. No timers, UI controls, provider SQL or automatic write retries. Canonical receipts are
/// retained/registered before the next await. Stamp creation/move belongs to B12; existing stamp removal is supported.</remarks>
public sealed class DocumentSignaturesViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentSignatureService service;
    private readonly SignaturePostCommitService followups;
    private readonly ISignatureDocumentPreparation preparation;
    private readonly IDocumentSignatureInteraction interaction;
    private readonly WorkHistoryViewModel history;
    private readonly int workspaceEmployeeId;
    private readonly AsyncUiCommand[] commands;
    private Task? disposal;
    private bool stopping;
    private bool commandCommitted;
    private bool commandRemoval;
    /// <summary>Неизменяемые полномочия и идентификатор формы или изображения; не следуют неявно за позднейшим выделением интерфейса.</summary>
    public DocumentSignatureScope Scope { get; }
    /// <summary>Текущее отдельное состояние отображения и доступных действий; очищается при отзыве прав.</summary>
    public DocumentSignatureSnapshot? Snapshot { get; private set; }
    /// <summary>Фактическое последнее подтверждение подписи, сохраняемое даже при отмене последующего сообщения или рабочего действия.</summary>
    public DocumentSignatureReceipt? LastReceipt { get; private set; }
    /// <summary>Безопасное состояние панели, независимое от текста документа и сообщения.</summary>
    public string Status { get; private set; } = "Загрузка подписей…";
    /// <summary>Состояние управляет элементами; записанная подпись никогда не помечается как неудачная запись.</summary>
    public DocumentSignatureEditorState State { get; private set; }
    /// <summary>Рабочее пространство владельца обязано обновиться после любой попытки изменения или последующих действий.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>Одна команда удерживает состояние панели до завершения всех запросов пользователю, записей и последующих действий.</summary>
    public bool IsBusy => State is DocumentSignatureEditorState.Loading or DocumentSignatureEditorState.Preparing or
        DocumentSignatureEditorState.Confirming or DocumentSignatureEditorState.Writing or DocumentSignatureEditorState.Followups;
    /// <summary>Явная команда чтения и сверки; не очищает неопределённую глобальную историю автоматически.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Параметр задаёт обычную, первичную, окончательную или аннулирующую подпись; редактор штампа изображения является отдельным процессом.</summary>
    public AsyncUiCommand AddCommand { get; }
    /// <summary>Параметр — действительный положительный идентификатор подписи из загруженных строк.</summary>
    public AsyncUiCommand RemoveCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Сигнал недействительности после попытки для очереди уведомлений владельца; подписчикам запрещён блокирующий ввод-вывод.</summary>
    public event EventHandler? RefreshRequested;

    /// <summary>Фиксирует зависимости без ввода-вывода. Сотрудник рабочего пространства отличается от подписывающего лица и повторно проверяется рабочими портами.</summary>
    public DocumentSignaturesViewModel(DocumentSignatureService service, SignaturePostCommitService followups,
        ISignatureDocumentPreparation preparation, IDocumentSignatureInteraction interaction, WorkHistoryViewModel history,
        DocumentSignatureScope scope, int workspaceEmployeeId, ILogger<DocumentSignaturesViewModel> logger)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scope.DocumentId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workspaceEmployeeId);
        if (scope.ImageId is <= 0) throw new ArgumentException("Invalid signature scope.", nameof(scope));
        this.service = service; this.followups = followups; this.preparation = preparation; this.interaction = interaction;
        this.history = history; Scope = scope; this.workspaceEmployeeId = workspaceEmployeeId;
        LoadCommand = new((_, token) => LoadAsync(token), logger, _ => !stopping && !IsBusy, ReadFailed);
        AddCommand = new((parameter, token) => AddAsync((DocumentSignatureKind)parameter!, token), logger,
            parameter => CanMutate && parameter is DocumentSignatureKind kind && kind is DocumentSignatureKind.Primary or DocumentSignatureKind.Final or DocumentSignatureKind.Annul && Snapshot!.CanAdd(kind), WriteFailed);
        RemoveCommand = new((parameter, token) => RemoveAsync((int)parameter!, token), logger,
            parameter => CanMutate && parameter is int id && id > 0 && Snapshot!.Rows.Any(x => x.Id == id && x.CanRemove), WriteFailed);
        commands = [LoadCommand, AddCommand, RemoveCommand]; history.PropertyChanged += HistoryChanged;
    }

    private bool CanMutate => !stopping && State == DocumentSignatureEditorState.Viewing && Snapshot is not null && !history.IsBusy && !history.IsUncertain;
    private async Task LoadAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Signatures");
        State = DocumentSignatureEditorState.Loading; Status = "Загрузка подписей…"; Changed();
        try
        {
            Snapshot = await service.ReadAsync(Scope, token); State = Snapshot is null ? DocumentSignatureEditorState.Unavailable : DocumentSignatureEditorState.Viewing;
            Status = Snapshot is null ? "Документ или содержимое недоступны." : "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Snapshot = null; State = DocumentSignatureEditorState.Empty; Status = "Загрузка отменена."; }
        finally { Changed(); }
    }

    /// <summary>Проверка сохранения предшествует новому выбору; первое фактическое подтверждение входит в историю до последующих действий.</summary>
    private async Task AddAsync(DocumentSignatureKind kind, CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Signatures");
        commandCommitted = false; commandRemoval = false; State = DocumentSignatureEditorState.Preparing; Changed();
        // Фактический процесс изменений и сохранения резервирует и регистрирует собственное действие истории; аренда подписи не должна охватывать его.
        try
        {
            if (!await preparation.PrepareAsync(Scope, token)) { State = DocumentSignatureEditorState.Viewing; Status = "Подписание отменено."; Changed(); return; }
            token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { State = DocumentSignatureEditorState.Viewing; Status = "Подписание отменено."; Changed(); return; }
        catch { State = DocumentSignatureEditorState.Viewing; Changed(); throw; }
        using var reservation = history.TryBeginDocumentAction();
        if (reservation is null) { State = DocumentSignatureEditorState.Viewing; Status = "История занята или требует проверки. Подпись не начата."; Changed(); return; }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, reservation.Token); token = linked.Token;
        bool attempted = false, committed = false, following = false, degraded = false;
        State = DocumentSignatureEditorState.Preparing; Changed();
        try
        {
            var original = await service.ReadAsync(Scope, token); token.ThrowIfCancellationRequested();
            if (original is null) { Unavailable(); return; }
            Snapshot = original;
            if (!original.CanAdd(kind)) { State = DocumentSignatureEditorState.Conflict; Status = "Возможность подписания изменилась. Обновите подписи."; return; }
            State = DocumentSignatureEditorState.Confirming; Changed();
            var intent = kind == DocumentSignatureKind.Primary && original.Employees.Length == 1
                ? new DocumentSignatureIntent(kind, original.Employees[0].Id, true, false)
                : await interaction.ChooseAsync(original, kind, token);
            token.ThrowIfCancellationRequested();
            if (intent is null) { State = DocumentSignatureEditorState.Viewing; Status = "Подписание отменено."; return; }
            if (intent.Kind != kind || !DocumentSignatureRules.CanAdd(original, intent)) throw new InvalidDataException("Invalid signer decision.");
            State = DocumentSignatureEditorState.Writing; attempted = true; NeedsRefresh = true; Changed();
            var receipt = await service.AddAsync(original, intent, token); LastReceipt = receipt;
            if (!Apply(receipt)) return;
            committed = commandCommitted = true; reservation.RecordSignature(original, receipt, true);
            State = DocumentSignatureEditorState.Followups; following = true; Changed();
            await foreach (var item in followups.RunAsync(original, intent, receipt, workspaceEmployeeId, token))
            {
                if (item.ReadReceipt is { } read) reservation.RecordRead(read);
                if (item.WorkReceipt is { } work) reservation.RecordBatch(work);
                if (item.Uncertain) reservation.MarkUncertain(); degraded |= item.Failed;
                if (item.Step == SignatureFollowupStep.MessageReady)
                {
                    // Редактор сообщений владеет обычными регистрациями истории; все предшествующие подтверждения подписи, чтения и работы уже записаны.
                    following = false; reservation.Dispose(); token.ThrowIfCancellationRequested();
                    await interaction.OpenMessageAsync(Scope.DocumentId, item.MessageText!, token);
                }
            }
            following = false;
            Snapshot = await service.ReadAsync(Scope, token);
            State = Snapshot is null ? DocumentSignatureEditorState.Unavailable : degraded ? DocumentSignatureEditorState.FollowupsIncomplete : DocumentSignatureEditorState.Viewing;
            Status = degraded ? "Подпись записана. Часть последующих действий не завершена; проверьте сообщения и расположения."
                : Snapshot is null ? "Подпись записана. Документ больше недоступен в этом источнике." : "Подпись записана.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (attempted && !committed || following) reservation.MarkUncertain();
            State = committed ? DocumentSignatureEditorState.FollowupsIncomplete : attempted ? DocumentSignatureEditorState.Uncertain : DocumentSignatureEditorState.Viewing;
            Status = committed ? "Подпись записана. Последующие действия отменены; проверьте сообщения и расположения." : attempted ? "Результат подписи требует проверки." : "Подписание отменено.";
        }
        catch (DocumentSignatureException error)
        {
            if (!committed && error.MayHaveCommitted || following) reservation.MarkUncertain();
            State = committed ? DocumentSignatureEditorState.FollowupsIncomplete : error.MayHaveCommitted ? DocumentSignatureEditorState.Uncertain : DocumentSignatureEditorState.Viewing;
            Status = committed ? "Подпись записана. Не удалось завершить обновление или последующие действия." : error.Message;
        }
        catch (Exception)
        { if (attempted && !committed || following) reservation.MarkUncertain(); State = committed ? DocumentSignatureEditorState.FollowupsIncomplete : attempted ? DocumentSignatureEditorState.Uncertain : DocumentSignatureEditorState.Viewing; throw; }
        finally { Changed(); if (attempted) RequestRefresh(); }
    }

    /// <summary>Сохраняет исходное поведение удаления собственной подписи; чужая и финансовая требуют неизменяемого явного подтверждения.</summary>
    private async Task RemoveAsync(int signatureId, CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Signatures");
        commandCommitted = false; commandRemoval = true;
        using var reservation = history.TryBeginDocumentAction(); if (reservation is null) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, reservation.Token); token = linked.Token;
        var original = Snapshot!; var row = original.Rows.Single(x => x.Id == signatureId);
        bool attempted = false; State = DocumentSignatureEditorState.Confirming; Changed();
        try
        {
            bool financial = Scope.ImageId is null && row.Kind == DocumentSignatureKind.Final && original.ConfirmationTransactionCount > 0;
            var choice = financial || row.ActorId != original.Properties.ActorId ? await interaction.ConfirmRemoveAsync(original, row, token) : new(true, false);
            token.ThrowIfCancellationRequested();
            if (!choice.Confirmed) { State = DocumentSignatureEditorState.Viewing; Status = "Снятие подписи отменено."; return; }
            if (!DocumentSignatureRules.CanRemove(original, signatureId, choice.RemoveConfirmationTransactions))
            { State = DocumentSignatureEditorState.Viewing; Status = "Подпись нельзя снять с выбранными условиями."; return; }
            State = DocumentSignatureEditorState.Writing; attempted = true; NeedsRefresh = true; Changed();
            var receipt = await service.RemoveAsync(original, signatureId, choice.RemoveConfirmationTransactions, token); LastReceipt = receipt;
            if (!Apply(receipt)) return;
            commandCommitted = true; reservation.RecordSignature(original, receipt, false); Status = receipt.RemovedConfirmationTransactions > 0
                ? "Подпись и подтверждаемые финансовые операции удалены. Это действие нельзя отменить через историю." : "Подпись снята.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { if (attempted) reservation.MarkUncertain(); State = attempted ? DocumentSignatureEditorState.Uncertain : DocumentSignatureEditorState.Viewing; Status = attempted ? "Результат снятия подписи требует проверки." : "Снятие подписи отменено."; }
        catch (DocumentSignatureException error)
        { if (error.MayHaveCommitted) reservation.MarkUncertain(); State = error.MayHaveCommitted ? DocumentSignatureEditorState.Uncertain : DocumentSignatureEditorState.Viewing; Status = error.Message; }
        catch (Exception)
        { if (attempted && !commandCommitted) reservation.MarkUncertain(); State = commandCommitted ? DocumentSignatureEditorState.Viewing : attempted ? DocumentSignatureEditorState.Uncertain : DocumentSignatureEditorState.Viewing; throw; }
        finally { Changed(); if (attempted) RequestRefresh(); }
    }
    private bool Apply(DocumentSignatureReceipt receipt)
    {
        switch (receipt.Outcome)
        {
            case DocumentSignatureOutcome.Committed: Snapshot = receipt.Snapshot; State = DocumentSignatureEditorState.Viewing; return true;
            case DocumentSignatureOutcome.Conflict: State = DocumentSignatureEditorState.Conflict; Status = "Подписи или условия изменились. Обновите список перед повторным действием."; return false;
            case DocumentSignatureOutcome.Denied: Unavailable(); return false;
            default: throw new InvalidDataException("Unknown signature outcome.");
        }
    }
    private void Unavailable() { Snapshot = null; State = DocumentSignatureEditorState.Unavailable; Status = "Документ, содержимое или права недоступны."; }
    private void ReadFailed() { if (!stopping) { Snapshot = null; State = DocumentSignatureEditorState.Empty; Status = "Не удалось загрузить подписи."; Changed(); } }
    private void WriteFailed() { if (!stopping) { if (State is not (DocumentSignatureEditorState.FollowupsIncomplete or DocumentSignatureEditorState.Uncertain)) State = DocumentSignatureEditorState.Conflict; Status = commandCommitted ? "Подпись изменена. Проверьте обновление и последующие действия." : "Не удалось завершить действие. Обновите подписи."; Changed(); } }
    private void HistoryChanged(object? sender, PropertyChangedEventArgs args) { if (!stopping) { AddCommand.NotifyCanExecuteChanged(); RemoveCommand.NotifyCanExecuteChanged(); } }
    private void RequestRefresh()
    {
        // Сброс актуальности не должен скрывать действительное подтверждение БД или превращать запись в кажущуюся ошибку.
        try { RefreshRequested?.Invoke(this, new SignatureRefreshEventArgs57(Scope, commandCommitted, commandRemoval)); } catch { }
    }
    private void Changed() { if (!stopping) { PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged(); } }
    /// <summary>Отменяет запросы пользователю и ввод-вывод, ожидает команды и снимает подписки истории до исчезновения представления.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    { stopping = true; history.PropertyChanged -= HistoryChanged; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask())); State = DocumentSignatureEditorState.Closed; PropertyChanged = null; RefreshRequested = null; }
}
