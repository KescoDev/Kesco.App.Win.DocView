using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Explicit confirmation of actual pending groups/current link targets, including all listed country warnings.</summary>
/// <remarks>UI adapter owns/closes its prompt when cancellation fires; it must return within the view's deadline.</remarks>
public interface IDocumentSaveCompletionInteraction
{
    /// <summary>Returns true only after the user approves this actual review; no hidden completion action.</summary>
    Task<bool> ConfirmAsync(DocumentSaveCompletionReview review, CancellationToken token);
}

/// <summary>Portable recovery review/explicit missing-group continuation for an already saved document.</summary>
/// <remarks>Opened by B13 recovery composition under original operation identity. Each action owns a finite
/// awaited task, including prompt closure. A new continuation requires fresh review and confirmation;
/// recovery never writes missing groups. Close cancels/joins commands without deleting durable evidence.</remarks>
public sealed class DocumentSaveCompletionViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentSaveCoordinator saves;
    private readonly IDocumentSaveCompletionInteraction interaction;
    private readonly ILogger<DocumentSaveCompletionViewModel> logger;
    private CancellationTokenSource? active;
    private Task? shutdown;
    private bool closing;
    private readonly DocumentSaveResult? original;

    /// <summary>Captures exact operation and borrowed services without initiating file/database IO.</summary>
    public DocumentSaveCompletionViewModel(Guid operationId, DocumentSaveCoordinator saves,
        IDocumentSaveCompletionInteraction interaction, ILogger<DocumentSaveCompletionViewModel> logger,
        DocumentSaveResult? original = null)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An exact saved operation is required.");
        OperationId = operationId; this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        if (original is not null && original.OperationId != operationId) throw new ArgumentException("Original save identity differs.");
        this.original = original; Result = original;
        State = original is null ? DocumentSaveDialogState.Editing : original.IsComplete && !original.CleanupRequired ? DocumentSaveDialogState.Completed : DocumentSaveDialogState.ReconciliationRequired;
        Status = original?.CleanupRequired == true ? "Проверьте освобождение рабочих файлов сохранения." : original?.IsComplete == true ? "Документ сохранён; обязательные действия завершены." : saves.CanContinueCompletion ? "Проверьте незавершённые действия сохранения." :
            "Доступна проверка результата. Завершение действий для этого провайдера недоступно.";
        ReviewCommand = new((_, token) => ReviewAsync(token), logger, _ => !closing && !IsBusy && saves.CanContinueCompletion);
        ContinueCommand = new((_, token) => ContinueAsync(token), logger, _ => !closing && !IsBusy &&
            saves.CanContinueCompletion && Review is { Missing: not DocumentSaveRequiredSteps.None } && Result?.IsComplete != true);
        RecoverCommand = new((_, token) => RecoverAsync(token), logger, _ => !closing && !IsBusy);
        ReviewCommand.PropertyChanged += CommandChanged; ContinueCommand.PropertyChanged += CommandChanged;
        RecoverCommand.PropertyChanged += CommandChanged;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Original save identity; continuation never allocates another document/image.</summary>
    public Guid OperationId { get; }
    /// <summary>Actual latest readonly review, cleared after any submitted continuation or recovery.</summary>
    public DocumentSaveCompletionReview? Review { get; private set; }
    /// <summary>Actual coordinator observation; positive IDs alone do not establish complete save.</summary>
    public DocumentSaveResult? Result { get; private set; }
    /// <summary>True only when this action produced a matching coordinator observation; retained historical facts alone are not a new check.</summary>
    public bool HasCurrentResult { get; private set; }
    /// <summary>Closed UI lifecycle state independent of provider internals.</summary>
    public DocumentSaveDialogState State { get; private set; } = DocumentSaveDialogState.Editing;
    /// <summary>Concise user-facing outcome without raw errors/paths or document contents.</summary>
    public string Status { get; private set; }
    /// <summary>True until the current command/prompt actually finishes, including cooperative cancellation.</summary>
    public bool IsBusy => ReviewCommand.IsRunning || ContinueCommand.IsRunning || RecoverCommand.IsRunning;
    /// <summary>Reads only current saved content and original still-required group identities.</summary>
    public AsyncUiCommand ReviewCommand { get; }
    /// <summary>Fresh review and explicit approval precede each missing-group attempt; file dispatch is absent.</summary>
    public AsyncUiCommand ContinueCommand { get; }
    /// <summary>Reads/journals only the exact operation's outcome, without replaying groups or optional actions.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Safe identity captions from actual observations; absent identities remain explicitly unknown.</summary>
    public string IdentityStatus => Result?.Identities is { } ids ? $"Документ: {ids.DocumentId}; изображение: {ids.ImageId}" : "Идентификаторы пока не подтверждены.";
    /// <summary>Physical confirmation uses coordinator phase/outcome evidence, never merely positive IDs.</summary>
    public string ContentStatus => Review is { Content.ContentConfirmed: true } ? "Содержимое сохранённого файла подтверждено." :
        Result is { Outcome: DocumentSaveOutcome.Committed, Phase: DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed }
        ? HasCurrentResult ? "Содержимое сохранённого файла подтверждено." : "Содержимое подтверждено предыдущим результатом."
        : "Содержимое файла ещё не подтверждено.";
    /// <summary>Mode comes from current provider review, never inferred from positive IDs.</summary>
    public string CapabilityStatus => !saves.CanContinueCompletion ? "Завершение для этого провайдера недоступно." :
        Review is { } review ? ModeCaption(review.Mode) : "Для завершения сначала проверьте сохранение.";
    /// <summary>Closed, bounded list of original groups and their actual confirmation state.</summary>
    public IReadOnlyList<string> Groups => GroupCaptions(Review?.Required ?? Result?.Required ?? DocumentSaveRequiredSteps.None,
        Review?.Content.Completed ?? Result?.Completed ?? DocumentSaveRequiredSteps.None);
    /// <summary>Shared safe vocabulary used by recovery and explicit confirmation views.</summary>
    public static string ModeCaption(DocumentSaveMode mode) => mode switch
    {
        DocumentSaveMode.NewDocument => "Новый документ",
        DocumentSaveMode.NewImage => "Новое изображение",
        DocumentSaveMode.ReplaceImage => "Замена изображения",
        DocumentSaveMode.PrintedForm => "Печатная форма",
        DocumentSaveMode.CopyImage => "Копия изображения",
        _ => "Режим не подтверждён"
    };
    /// <summary>Formats at most three known required groups; no document contents or personal labels are exposed.</summary>
    public static IReadOnlyList<string> GroupCaptions(DocumentSaveRequiredSteps required, DocumentSaveRequiredSteps completed)
    {
        var groups = new List<string>(3);
        Add(DocumentSaveRequiredSteps.PropertiesAndPersons, "Свойства и лица");
        Add(DocumentSaveRequiredSteps.Links, "Связи документов"); Add(DocumentSaveRequiredSteps.FaxAssociation, "Привязка факса");
        return groups;
        void Add(DocumentSaveRequiredSteps group, string caption)
        { if ((required & group) != 0) groups.Add(caption + ((completed & group) != 0 ? " — подтверждено" : " — осталось завершить")); }
    }
    /// <summary>Shows exact current scalar targets of missing groups for user approval without dumping private requisites.</summary>
    /// <remarks>At most 2050 rows are derived from a validated immutable review. The owned prompt virtualizes
    /// these rows; captions/target IDs are presentation data and are never operational log payloads.</remarks>
    public static IReadOnlyList<string> CompletionDetails(DocumentSaveCompletionReview review)
    {
        review.Validate(); var details = new List<string>();
        if ((review.Missing & DocumentSaveRequiredSteps.PropertiesAndPersons) != 0)
        {
            details.Add($"Тип документа: {review.OriginalProperties.Values.TypeId}");
            foreach (var person in review.OriginalProperties.EditablePersonIds) details.Add($"Лицо: {person}");
        }
        if ((review.Missing & DocumentSaveRequiredSteps.Links) != 0)
            foreach (var link in review.Links)
                details.Add($"{(link.Direction == CatalogLinkDirection.Bases ? "Основание" : "Результат")}: документ {link.Target.DocumentId}" +
                    (link.FieldId is { } field ? $"; поле {field}" : "") + (link.AlreadyPresent ? " (уже есть)" : ""));
        if ((review.Missing & DocumentSaveRequiredSteps.FaxAssociation) != 0 && review.Fax is { } fax)
            details.Add($"{(fax.Incoming ? "Входящий" : "Исходящий")} факс: {fax.FaxId}");
        return details;
    }
    /// <summary>Requests cancellation while ownership remains with the awaited command.</summary>
    public void CancelCurrent() => active?.Cancel();

    private Task ReviewAsync(CancellationToken token) => RunAsync(DocumentSaveDialogState.Reviewing, "Проверка сохранённого документа…",
        async ct =>
        {
            Review = ValidateReview(await saves.ReadCompletionAsync(OperationId, ct));
            Set(DocumentSaveDialogState.Editing, Review.Missing == DocumentSaveRequiredSteps.None ?
                "Обязательные действия завершены. Проверьте результат операции." : "Проверьте оставшиеся действия перед подтверждением.");
        }, token);

    /// <summary>Always refreshes before prompting; a changed state after approval is rejected by provider CAS.</summary>
    private Task ContinueAsync(CancellationToken token) => RunAsync(DocumentSaveDialogState.Reviewing, "Обновление данных перед завершением…",
        async ct =>
        {
            Review = ValidateReview(await saves.ReadCompletionAsync(OperationId, ct)); Changed();
            if (Review.Missing == DocumentSaveRequiredSteps.None)
            { Apply(await saves.RecoverAsync(OperationId, ct)); return; }
            Set(DocumentSaveDialogState.Confirming, "Подтвердите завершение оставшихся действий.");
            if (!await interaction.ConfirmAsync(Review, ct))
            { Set(DocumentSaveDialogState.Editing, "Завершение действий отменено."); return; }
            ct.ThrowIfCancellationRequested();
            var approval = new DocumentSaveCompletionApproval(Guid.NewGuid(), Review, Review.RequiredConfirmations);
            Review = null; Set(DocumentSaveDialogState.Saving, "Завершение оставшихся действий…");
            Apply(await saves.ContinueCompletionAsync(approval, ct));
        }, token);

    private Task RecoverAsync(CancellationToken token) => RunAsync(DocumentSaveDialogState.Recovering, "Проверка результата сохранения…",
        async ct =>
        {
            Review = null;
            if (Apply(await saves.RecoverAsync(OperationId, ct)) && saves.CanContinueCompletion &&
                Result is { IsComplete: false, Phase: DocumentSavePhase.ContentConfirmed })
            { Review = ValidateReview(await saves.ReadCompletionAsync(OperationId, ct)); Changed(); }
        }, token);

    /// <summary>Owns deadline/prompt/provider task and safe errors; no review data is sent to the logging engine.</summary>
    private async Task RunAsync(DocumentSaveDialogState state, string status, Func<CancellationToken, Task> action, CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = linked;
        HasCurrentResult = false; Set(state, status);
        try { await action(linked.Token); }
        catch (OperationCanceledException)
        { Review = null; Set(DocumentSaveDialogState.ReconciliationRequired, "Действие отменено. Проверьте фактический результат."); }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Save completion view failed: {OperationId}; {ExceptionType}", OperationId, error.GetType().Name); } catch { }
            Review = null; Set(DocumentSaveDialogState.ReconciliationRequired, "Не удалось завершить действие. Проверьте результат или обновите данные.");
        }
        finally { active = null; Changed(); }
    }

    private bool Apply(DocumentSaveResult result)
    {
        if (result.OperationId == OperationId && result is
            {
                Outcome: DocumentSaveOutcome.OutcomeUnknown, Phase: DocumentSavePhase.Accepted,
                Identities: null, Required: DocumentSaveRequiredSteps.None, Issue: DocumentSaveIssue.ReconciliationRequired
            })
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Запись сохранения не найдена. Требуется сверка результата."); return false; }
        if (result.OperationId != OperationId || original is not null &&
            (result.Backend != original.Backend || result.Required != original.Required ||
             original.Identities is not null && result.Identities != original.Identities || (result.Completed & original.Completed) != original.Completed) ||
            Result is { } prior && (prior.Identities is not null && result.Identities != prior.Identities || (result.Completed & prior.Completed) != prior.Completed))
            throw new InvalidDataException("Completion escaped original save provenance.");
        Result = result; Review = null; HasCurrentResult = true;
        Set(result.IsComplete && !result.CleanupRequired ? DocumentSaveDialogState.Completed : DocumentSaveDialogState.ReconciliationRequired,
            result.CleanupRequired ? "Проверьте освобождение рабочих файлов сохранения." : result.IsComplete ? "Документ сохранён; обязательные действия завершены." :
                "Сохранение завершено частично или не подтверждено. Проверьте результат и оставшиеся действия.");
        return true;
    }
    /// <summary>Binds fresh provider observations to the captured operation; current revisions remain provider-owned.</summary>
    private DocumentSaveCompletionReview ValidateReview(DocumentSaveCompletionReview review)
    {
        review.Validate();
        if (review.OperationId != OperationId || original is not null &&
            (review.Content.Backend != original.Backend || review.Required != original.Required ||
             original.Identities is not null && review.Content.Identities != original.Identities) ||
            Result?.Identities is { } ids && review.Content.Identities != ids)
            throw new InvalidDataException("Review escaped original save provenance.");
        return review;
    }
    private void Set(DocumentSaveDialogState state, string status) { State = state; Status = status; Changed(); }
    private void Changed()
    {
        ObserveNotification(ReviewCommand.NotifyCanExecuteChanged); ObserveNotification(ContinueCommand.NotifyCanExecuteChanged);
        ObserveNotification(RecoverCommand.NotifyCanExecuteChanged); ObserveNotification(() => PropertyChanged?.Invoke(this, new(null)));
    }
    /// <summary>A faulty bound-view callback is logged safely and cannot orphan cancellation/drain or command admission.</summary>
    private void ObserveNotification(Action notify)
    { try { notify(); } catch (Exception error) { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Completion view notification failed with {ExceptionType}", error.GetType().Name); } catch { } } }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();

    /// <summary>Publishes one close task before callbacks, cancels and joins prompts/commands; shared services remain borrowed.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainAsync(completion); return new(shutdown);
    }
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true; ObserveNotification(() => active?.Cancel()); await ReviewCommand.DisposeAsync(); await ContinueCommand.DisposeAsync(); await RecoverCommand.DisposeAsync();
            ReviewCommand.PropertyChanged -= CommandChanged; ContinueCommand.PropertyChanged -= CommandChanged; RecoverCommand.PropertyChanged -= CommandChanged;
            Set(DocumentSaveDialogState.Closed, "Окно проверки закрыто."); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
