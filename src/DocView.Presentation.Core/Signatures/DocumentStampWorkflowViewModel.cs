using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Одно зафиксированное фактическое изображение или представление страницы для пользовательского действия со штампом; никогда не ссылка на изменяемый текущий выбор.</summary>
public sealed record DocumentStampTarget(DocumentReadContext Context, DocumentImageMetadata Image, int PageIndex,
    int ViewQuarterTurns, PageFrame Frame);

/// <summary>Принадлежащие владельцу взаимодействия рабочего стола вокруг переносимых моделей выбора и указателя, заменяемые для другой библиотеки интерфейса.</summary>
public interface IDocumentStampInteraction
{
    /// <summary>Выполняет выбор по метаданным или только выбранным элементам; null означает отмену. Адаптер владеет окном, закрывает его и ожидает освобождения модели.</summary>
    Task<DocumentStampPlacementDraft?> ChooseAsync(DocumentSignatureSnapshot baseline, CancellationToken token);
    /// <summary>Возвращает одно зафиксированное предложение указателя или null; смена цели и отмена закрывают временный слой и взаимодействие.</summary>
    Task<DocumentStampPlacementProposal?> PlaceAsync(DocumentStampPlacementDraft draft, DocumentStampPageReview page,
        DocumentStampTarget target, CancellationToken token);
}

/// <summary>Явные фазы одного действия со штампом; неопределённая запись и отказ из-за несохранённого изображения отличаются от отмены.</summary>
public enum DocumentStampWorkflowState
{
    /// <summary>Зафиксированный владелец ещё не начал работу.</summary>
    Ready,
    /// <summary>Читаются текущий источник и права.</summary>
    Reviewing,
    /// <summary>Ожидается обычный выбор штампа или подготовка просмотра DSP.</summary>
    Choosing,
    /// <summary>Одно подготовленное временное растровое изображение следует за указателем.</summary>
    Placing,
    /// <summary>Ожидается одна запись с резервированием истории и источника.</summary>
    Writing,
    /// <summary>Фактическое серверное подтверждение сохранено.</summary>
    Committed,
    /// <summary>Отмена пользователем или контекстом завершена без неопределённой записи.</summary>
    Cancelled,
    /// <summary>Проверка источника изменилась или текущее действие недоступно.</summary>
    Conflict,
    /// <summary>Существующий закрытый черновик требует реального сохранения до следующего действия со штампом.</summary>
    NeedsSave,
    /// <summary>Внешняя запись могла зафиксироваться; повтор запрещён до явной проверки.</summary>
    Uncertain,
    /// <summary>Безопасная ошибка подготовки или допуска завершила действие.</summary>
    Failed
}

/// <summary>Переносимый владелец полного действия со штампом на чистом изображении, включая фактическое подтверждение и историю до любого уведомления об обновлении.</summary>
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

    /// <summary>Текущая фаза действия; подтверждённая запись никогда не перезаписывается поздней отменой.</summary>
    public DocumentStampWorkflowState State { get; private set; }
    /// <summary>Безопасный результат для пользователя без исходных ошибок SQL, собственного механизма или закрытого содержимого.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Сохранённое фактическое серверное подтверждение, доступное и после освобождения моделью своего кадра.</summary>
    public DocumentSignatureReceipt? LastReceipt { get; private set; }
    /// <summary>Исходный идентификатор документа, представления которого должны обновиться после фиксации, конфликта или неопределённости.</summary>
    public int DocumentId { get; }
    /// <summary>Одно наблюдаемое действие; параметр содержит обычный Stamp или Internal, а не замещающего исполнителя.</summary>
    public AsyncUiCommand BeginCommand { get; }
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Родитель публикует недействительность для DocumentId, даже если теперь выбран другой документ.</summary>
    public event EventHandler? RefreshRequested;

    /// <summary>Фиксирует фактически отображённое изображение без ввода-вывода и открытия запроса.</summary>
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

    /// <summary>Наблюдает все запросы, чтения и записи; регистрация успешного подтверждения и истории предшествует любому последующему обратному вызову.</summary>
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

    /// <summary>Выводит зафиксированную цель из обращения при навигации владельца; отмена никогда не стирает подтверждённый результат.</summary>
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
    /// <summary>Отменяет ожидающие взаимодействия и дожидается принадлежащей модели команды до освобождения заимствованного кадра и зависимостей.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; lifetime.Cancel(); await BeginCommand.DisposeAsync();
        target = null; lifetime.Dispose(); PropertyChanged = null; RefreshRequested = null;
    }
}
