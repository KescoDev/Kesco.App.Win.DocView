using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>One captured actual image/page rendition for a user-initiated stamp action; never a movable current-selection reference.</summary>
public sealed record DocumentStampTarget(DocumentReadContext Context, DocumentImageMetadata Image, int PageIndex,
    int ViewQuarterTurns, PageFrame Frame);

/// <summary>Owned desktop interactions around the portable chooser/pointer models, replaceable for a different UI framework.</summary>
public interface IDocumentStampInteraction
{
    /// <summary>Runs the metadata/selected-only chooser; null means cancel. Adapter owns/dismisses its window and awaits its model disposal.</summary>
    Task<DocumentStampPlacementDraft?> ChooseAsync(DocumentSignatureSnapshot baseline, CancellationToken token);
    /// <summary>Returns one captured pointer proposal or null; target changes/cancellation dismiss the transient layer and interaction.</summary>
    Task<DocumentStampPlacementProposal?> PlaceAsync(DocumentStampPlacementDraft draft, DocumentStampPageReview page,
        DocumentStampTarget target, CancellationToken token);
}

/// <summary>Explicit phases of one stamp action; an uncertain write and an unsaved-image refusal are distinct from cancellation.</summary>
public enum DocumentStampWorkflowState
{
    /// <summary>Captured owner has not started work.</summary>
    Ready,
    /// <summary>Current source/rights are being read.</summary>
    Reviewing,
    /// <summary>Ordinary stamp choice or DSP preview preparation is pending.</summary>
    Choosing,
    /// <summary>One prepared transient bitmap follows the pointer.</summary>
    Placing,
    /// <summary>One history/source-reserved write is pending.</summary>
    Writing,
    /// <summary>An actual server receipt has been retained.</summary>
    Committed,
    /// <summary>User/context cancellation completed without an uncertain write.</summary>
    Cancelled,
    /// <summary>The source review changed or a current action is unavailable.</summary>
    Conflict,
    /// <summary>An existing private draft requires a real save before another stamp action.</summary>
    NeedsSave,
    /// <summary>The external write may have committed; no repeat before explicit review.</summary>
    Uncertain,
    /// <summary>A safe preparation/admission failure ended the action.</summary>
    Failed
}

/// <summary>Portable owner of the complete clean-image stamp action, including actual receipt/history before any refresh notification.</summary>
/// <remarks>Parent creates one model per captured user action, serializes calls on its presentation context, invalidates
/// on source/page/viewport changes and drains disposal before releasing dependencies. Prompts are cancellable owned user
/// interactions, not background work or DB transactions. Application deadlines bound I/O. Only the final write holds
/// shared history exclusion. Dirty-save remains B13; this state never declares a draft saved or retries a mutation.</remarks>
public sealed class DocumentStampWorkflowViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private DocumentStampTarget? target;
    private readonly DocumentContentCatalog content;
    private readonly DocumentSignatureService signatures;
    private readonly DocumentStampOverlayService overlays;
    private readonly DocumentStampPlacementService placement;
    private readonly DocumentStampCommitService commits;
    private readonly IDocumentStampInteraction interaction;
    private readonly WorkHistoryViewModel history;
    private readonly ILogger logger;
    private readonly CancellationToken ownerToken;
    private readonly CancellationTokenSource lifetime = new();
    private bool invalidated, stopping;
    private Task? disposal;

    /// <summary>Current action phase; a confirmed write is never overwritten by late cancellation.</summary>
    public DocumentStampWorkflowState State { get; private set; }
    /// <summary>Safe user-facing outcome, without raw SQL/native errors or private contents.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Retained actual server receipt, also available after this model releases its frame during disposal.</summary>
    public DocumentSignatureReceipt? LastReceipt { get; private set; }
    /// <summary>Original document identity whose views must refresh after commit/conflict/uncertainty.</summary>
    public int DocumentId { get; }
    /// <summary>One observed action; parameter is ordinary Stamp or Internal, never a substitute actor.</summary>
    public AsyncUiCommand BeginCommand { get; }
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Parent publishes invalidation for DocumentId, even if another document is now selected.</summary>
    public event EventHandler? RefreshRequested;

    /// <summary>Captures the actual rendered image without performing I/O or starting a prompt.</summary>
    public DocumentStampWorkflowViewModel(DocumentStampTarget target, DocumentContentCatalog content, DocumentSignatureService signatures,
        DocumentStampOverlayService overlays, DocumentStampPlacementService placement, DocumentStampCommitService commits,
        IDocumentStampInteraction interaction, WorkHistoryViewModel history, ILogger<DocumentStampWorkflowViewModel> logger,
        CancellationToken ownerToken = default)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(target.Image);
        if (target.Context is null || target.Frame is null || target.Image.ImageId <= 0 || target.Image.DocumentId <= 0 ||
            target.PageIndex < 0 || target.PageIndex >= target.Frame.PageCount || target.ViewQuarterTurns is < 0 or > 3)
            throw new ArgumentException("Invalid captured stamp target.", nameof(target));
        this.target = target; DocumentId = target.Image.DocumentId; this.content = content; this.signatures = signatures;
        this.overlays = overlays; this.placement = placement; this.commits = commits; this.interaction = interaction;
        this.history = history; this.logger = logger;
        this.ownerToken = ownerToken;
        BeginCommand = new((parameter, token) => BeginAsync((DocumentSignatureKind)parameter!, token), logger,
            parameter => !stopping && !invalidated && State == DocumentStampWorkflowState.Ready &&
                parameter is DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal);
    }

    /// <summary>Observes all prompts/reads/writes; successful receipt/history registration precedes every later callback.</summary>
    private async Task BeginAsync(DocumentSignatureKind kind, CancellationToken commandToken)
    {
        var captured = target!;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(commandToken, lifetime.Token, ownerToken);
        var token = linked.Token; WorkHistoryViewModel.DocumentHistoryLease? reservation = null;
        bool submitted = false, refresh = false;
        try
        {
            Set(DocumentStampWorkflowState.Reviewing, "Проверка изображения и прав на штамп…");
            var source = await content.RevalidatePageAsync(captured.Context, captured.Image, captured.PageIndex, token);
            if (captured.Frame.StampView is not { } view)
            { Set(DocumentStampWorkflowState.Failed, "Для этой страницы установка штампов пока недоступна."); return; }
            if (view.PageIndex != captured.PageIndex || view.QuarterTurns != source.StoredQuarterTurns || captured.ViewQuarterTurns != 0)
            { Set(DocumentStampWorkflowState.Conflict, "Для установки штампа обновите страницу и верните сохранённый поворот."); return; }
            var baseline = await signatures.ReadAsync(new(captured.Context, DocumentId, captured.Image.ImageId), token);
            if (baseline is null || !baseline.CanAdd(kind))
            { Set(DocumentStampWorkflowState.Conflict, "Установка штампа больше недоступна."); return; }
            token.ThrowIfCancellationRequested();
            Set(DocumentStampWorkflowState.Choosing, kind == DocumentSignatureKind.Internal ? "Подготовка ДСП…" : "Выберите штамп.");
            DocumentStampPlacementDraft? draft;
            if (kind == DocumentSignatureKind.Internal)
            {
                var prepared = await placement.PrepareInternalAsync(baseline, token);
                if (prepared.Outcome != DocumentStampReviewOutcome.Available)
                { Set(DocumentStampWorkflowState.Conflict, "Возможность установки ДСП изменилась."); return; }
                draft = prepared.Draft;
            }
            else draft = await interaction.ChooseAsync(baseline, token);
            token.ThrowIfCancellationRequested();
            if (draft is null) { Set(DocumentStampWorkflowState.Cancelled, "Установка штампа отменена."); return; }
            if (draft.Kind != kind || !baseline.HasSameRevision(draft.Baseline)) throw new InvalidDataException("Stamp choice changed target.");
            // The pre-chooser frame may contain stale DB layers even when its file revision is unchanged.
            var currentFrame = await content.RenderAsync(captured.Context, captured.Image, captured.PageIndex,
                captured.Frame.Width, captured.Frame.Height, captured.ViewQuarterTurns, token);
            if (currentFrame.StampView is not { } currentView || currentView.PageIndex != captured.PageIndex ||
                currentView.QuarterTurns != source.StoredQuarterTurns)
            { refresh = true; Set(DocumentStampWorkflowState.Conflict, "Страница изменилась во время выбора штампа. Обновите документ."); return; }
            var placementTarget = captured with { Frame = currentFrame };
            var page = await overlays.ReadPageAsync(baseline, checked(captured.PageIndex + 1), token);
            if (page.Outcome != DocumentStampReviewOutcome.Available || page.Review is not { } review || review.Rotation != source.StoredQuarterTurns * 90)
            { refresh = true; Set(DocumentStampWorkflowState.Conflict, "Страница или штампы изменились. Обновите документ."); return; }
            Set(DocumentStampWorkflowState.Placing, "Укажите положение штампа на странице.");
            var proposal = await interaction.PlaceAsync(draft, review, placementTarget, token);
            token.ThrowIfCancellationRequested();
            if (proposal is null) { Set(DocumentStampWorkflowState.Cancelled, "Установка штампа отменена."); return; }
            if (!ReferenceEquals(proposal.Draft, draft) || !ReferenceEquals(proposal.Page, review) || proposal.PageView != currentView)
                throw new InvalidDataException("Stamp placement changed target.");
            reservation = history.TryBeginDocumentAction();
            if (reservation is null) { Set(DocumentStampWorkflowState.Failed, "История занята или требует проверки. Штамп не записан."); return; }
            using var writeToken = CancellationTokenSource.CreateLinkedTokenSource(token, reservation.Token);
            writeToken.Token.ThrowIfCancellationRequested();
            Set(DocumentStampWorkflowState.Writing, "Запись штампа…"); submitted = true;
            var result = await commits.CommitAsync(proposal, writeToken.Token);
            if (result.Outcome == DocumentStampCommitOutcome.Committed)
            {
                LastReceipt = result.Receipt ?? throw new InvalidDataException("Missing committed stamp receipt.");
                reservation.RecordSignature(baseline, LastReceipt, added: true);
                refresh = true; Set(DocumentStampWorkflowState.Committed, "Штамп установлен.");
            }
            else if (result.Outcome == DocumentStampCommitOutcome.Unknown)
            { reservation.MarkUncertain(); refresh = true; Set(DocumentStampWorkflowState.Uncertain, "Результат записи штампа не подтверждён. Обновите подписи и проверьте результат."); }
            else if (result.Outcome == DocumentStampCommitOutcome.DraftDecisionRequired)
                Set(DocumentStampWorkflowState.NeedsSave, "Сначала сохраните изменения изображения. Штамп не записан.");
            else if (result.Outcome == DocumentStampCommitOutcome.Cancelled)
                Set(DocumentStampWorkflowState.Cancelled, "Установка штампа отменена.");
            else if (result.Outcome is DocumentStampCommitOutcome.Conflict or DocumentStampCommitOutcome.Denied)
            { refresh = true; Set(DocumentStampWorkflowState.Conflict, "Изображение, штамп или права изменились. Обновите документ."); }
            else Set(DocumentStampWorkflowState.Failed, "Штамп не записан. Повторите выбор после проверки документа.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && !submitted)
        { Set(DocumentStampWorkflowState.Cancelled, "Установка штампа отменена."); }
        catch (Exception error)
        {
            if (submitted) { reservation?.MarkUncertain(); refresh = true; }
            Set(LastReceipt is not null ? DocumentStampWorkflowState.Committed : submitted ? DocumentStampWorkflowState.Uncertain : DocumentStampWorkflowState.Failed,
                LastReceipt is not null ? "Штамп записан, но история или обновление окна не завершены. Проверьте документ." :
                submitted ? "Результат действия требует проверки. Обновите подписи перед повторной установкой." : "Не удалось подготовить установку штампа.");
            try { logger.LogWarning("Stamp workflow failed with {ExceptionType}; submitted {Submitted}", error.GetType().Name, submitted); } catch { }
        }
        finally
        {
            reservation?.Dispose();
            target = null;
            if (refresh) { try { RefreshRequested?.Invoke(this, EventArgs.Empty); } catch (Exception error) { try { logger.LogWarning("Stamp refresh notification failed with {ExceptionType}", error.GetType().Name); } catch { } } }
        }
    }

    /// <summary>Retires this captured target on owner navigation; cancellation never erases a confirmed receipt.</summary>
    public void Invalidate()
    {
        if (invalidated || stopping) return;
        invalidated = true; lifetime.Cancel(); BeginCommand.NotifyCanExecuteChanged();
        if (!BeginCommand.IsRunning)
        {
            target = null;
            if (LastReceipt is null && State != DocumentStampWorkflowState.Uncertain)
                Set(DocumentStampWorkflowState.Cancelled, "Страница или документ изменились.");
        }
    }
    private void Set(DocumentStampWorkflowState state, string status)
    {
        State = state; Status = status;
        try { PropertyChanged?.Invoke(this, new(null)); BeginCommand.NotifyCanExecuteChanged(); }
        catch (Exception error) { try { logger.LogWarning("Stamp state notification failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
    /// <summary>Cancels pending interactions and drains the owned command before releasing borrowed frame/dependencies.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; lifetime.Cancel(); await BeginCommand.DisposeAsync();
        target = null; lifetime.Dispose(); PropertyChanged = null; RefreshRequested = null;
    }
}
