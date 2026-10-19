using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Adapter seam to the owning document editor's real save/dirty guard; false cancels signing without writing.</summary>
public interface ISignatureDocumentPreparation
{
    /// <summary>Completes the actual required save or cancels. It must not pretend that unsaved content is committed.</summary>
    Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token);
}

/// <summary>Captured removal choice; confirmation of financial rows includes explicit disclosure that history cannot undo them.</summary>
public sealed record DocumentSignatureRemovalChoice(bool Confirmed, bool RemoveConfirmationTransactions);

/// <summary>Portable source signer/removal/message interactions; each implementation owns/dismisses its window on cancellation.</summary>
public interface IDocumentSignatureInteraction
{
    /// <summary>Chooses employee-for and source send/remove options for this immutable review; null means cancel.</summary>
    Task<DocumentSignatureIntent?> ChooseAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureKind kind, CancellationToken token);
    /// <summary>Confirms foreign/final-financial removal without silently acquiring a transaction-delete option.</summary>
    Task<DocumentSignatureRemovalChoice> ConfirmRemoveAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureRow row, CancellationToken token);
    /// <summary>Opens the normal explicit recipient editor after commit; closing it never reverses/repeats the signature.</summary>
    Task OpenMessageAsync(int documentId, string text, CancellationToken token);
}

/// <summary>One signature-panel phase; confirmed signing remains distinct from failed/cancelled later work.</summary>
public enum DocumentSignatureEditorState
{
    /// <summary>No authorized content snapshot has loaded.</summary>
    Empty,
    /// <summary>One read is active.</summary>
    Loading,
    /// <summary>Displaying current rows/capabilities.</summary>
    Viewing,
    /// <summary>The actual document save/dirty guard is running.</summary>
    Preparing,
    /// <summary>Signer/financial/foreign removal choice is pending.</summary>
    Confirming,
    /// <summary>One conditional signature write is active.</summary>
    Writing,
    /// <summary>The signature committed; separately observed read/work/message follow-ups are active.</summary>
    Followups,
    /// <summary>Review changed; explicit reload is required.</summary>
    Conflict,
    /// <summary>The signature write itself may have committed; no repeat before reconciliation.</summary>
    Uncertain,
    /// <summary>Signature committed but some follow-up did not complete; never retry the signature to retry follow-up.</summary>
    FollowupsIncomplete,
    /// <summary>Captured content/document authority is unavailable.</summary>
    Unavailable,
    /// <summary>Owner drained commands and released subscriptions.</summary>
    Closed
}

/// <summary>Portable B11 owner of exact-content signature rows, source chooser and ordered post-commit history registration.</summary>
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
    /// <summary>Immutable authority and form/image identity; never follows later UI selection implicitly.</summary>
    public DocumentSignatureScope Scope { get; }
    /// <summary>Current detached capability/display state; clear it on revocation.</summary>
    public DocumentSignatureSnapshot? Snapshot { get; private set; }
    /// <summary>Actual last signature receipt, retained even if a later message/work step is cancelled.</summary>
    public DocumentSignatureReceipt? LastReceipt { get; private set; }
    /// <summary>Safe panel status independent of document/message bodies.</summary>
    public string Status { get; private set; } = "Загрузка подписей…";
    /// <summary>Phase drives controls; a committed signature is never mislabelled as an unsuccessful write.</summary>
    public DocumentSignatureEditorState State { get; private set; }
    /// <summary>The owning workspace must refresh after any attempted mutation/follow-up.</summary>
    public bool NeedsRefresh { get; private set; }
    /// <summary>One command holds panel state until all prompts/writes/follow-ups finish.</summary>
    public bool IsBusy => State is DocumentSignatureEditorState.Loading or DocumentSignatureEditorState.Preparing or
        DocumentSignatureEditorState.Confirming or DocumentSignatureEditorState.Writing or DocumentSignatureEditorState.Followups;
    /// <summary>Explicit read/reconcile command; it never clears uncertain global history automatically.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Parameter is ordinary/primary/final/annul kind; image-stamp editor is a separate B12 workflow.</summary>
    public AsyncUiCommand AddCommand { get; }
    /// <summary>Parameter is the actual positive signature ID from the currently loaded rows.</summary>
    public AsyncUiCommand RemoveCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Post-attempt invalidation signal for the owning notification queue; subscribers must not run blocking I/O.</summary>
    public event EventHandler? RefreshRequested;

    /// <summary>Captures dependencies without I/O. Workspace employee is distinct from employee-for and is reauthorized by work ports.</summary>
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

    /// <summary>Save guard precedes a fresh chooser review; the first actual receipt enters history before follow-ups begin.</summary>
    private async Task AddAsync(DocumentSignatureKind kind, CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Signatures");
        commandCommitted = false; commandRemoval = false; State = DocumentSignatureEditorState.Preparing; Changed();
        // The real dirty/save workflow reserves/registers its own history action; do not hold the signature lease around it.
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
                    // Message editor owns its normal history registrations; every preceding signature/read/work receipt is already recorded.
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

    /// <summary>Preserves source own-removal behavior; foreign/financial removal uses an immutable explicit confirmation.</summary>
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
        // Invalidation must never obscure an actual database receipt or change a write into an apparent failure.
        try { RefreshRequested?.Invoke(this, new SignatureRefreshEventArgs57(Scope, commandCommitted, commandRemoval)); } catch { }
    }
    private void Changed() { if (!stopping) { PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged(); } }
    /// <summary>Cancels prompts/I/O, joins all commands and releases history subscriptions before its View disappears.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    { stopping = true; history.PropertyChanged -= HistoryChanged; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask())); State = DocumentSignatureEditorState.Closed; PropertyChanged = null; RefreshRequested = null; }
}
