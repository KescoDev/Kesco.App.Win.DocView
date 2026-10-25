using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable source AddDBDoc new-document review/save state, detached from WPF, files and database providers.</summary>
/// <remarks>Composition supplies current creation review, the owned save queue and UI interaction ports.
/// One observed command owns each action; input freezes while active. Normalization captures a separate candidate.
/// Local registration stays alive through submission, then requires fresh selection. Unknown outcomes permit
/// exact-ID recovery only, never a reconstructed dispatch. Close cancels/joins interaction and command tasks;
/// durable recovery evidence belongs to the coordinator/adapters, not this view. No native dirty checkpoint.</remarks>
public sealed partial class DocumentSaveViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentCreationReviewService review;
    private readonly DocumentSaveCoordinator saves;
    private readonly IDocumentSaveInteraction interaction;
    private readonly int actorId, archiveId;
    private readonly DocumentReadContext origin;
    private readonly DocumentSaveBackend backend;
    private readonly ILogger logger;
    private readonly EditorArchiveSaveIntent? editingSource;
    private readonly EditorAcquisitionSaveIntent? acquisitionEditingSource;
    private bool editingSourceConsumed;
    private Guid? submittedOperation;
    private DocumentSaveRequiredSteps submittedRequired;
    private DocumentSavePickedSource? picked;
    private CancellationTokenSource? active;
    private Task? shutdown;
    private bool closing;

    /// <summary>Captures an explicit native or same-catalog simulator scope; no source file or worker is opened.</summary>
    public DocumentSaveViewModel(DocumentCreationReviewService review, DocumentSaveCoordinator saves,
        IDocumentSaveInteraction interaction, int actorId, int archiveId, DocumentReadContext origin,
        DocumentSaveBackend backend, DocumentPropertyDraft initial, DocumentSaveDialogServices defaults,
        ILogger<DocumentSaveViewModel> logger, EditorArchiveSaveIntent? editingSource = null,
        EditorAcquisitionSaveIntent? acquisitionEditingSource = null)
    {
        if (actorId <= 0 || archiveId <= 0 || !Enum.IsDefined(backend) ||
            (backend == DocumentSaveBackend.SimulatorArchive) != (origin is SimulatorDocumentContext) ||
            origin is SimulatorDocumentContext stand && stand.ActorId != actorId) throw new ArgumentException("Invalid save dialog scope.");
        this.review = review ?? throw new ArgumentNullException(nameof(review));
        this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        this.actorId = actorId; this.archiveId = archiveId; this.origin = origin ?? throw new ArgumentNullException(nameof(origin));
        this.backend = backend; this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Input = initial ?? throw new ArgumentNullException(nameof(initial));
        this.defaults = defaults ?? throw new ArgumentNullException(nameof(defaults)); defaults.Validate(backend);
        if (defaults.InitialSource is not null && (editingSource is not null || acquisitionEditingSource is not null))
            throw new ArgumentException("Preselected local source cannot replace an editing source.");
        if ((defaults.CaptureSource is not null || defaults.CaptureFaxOperationId is not null) && (editingSource is not null || acquisitionEditingSource is not null))
            throw new ArgumentException("Capture-only review cannot replace an editing source.");
        if (defaults.AcquiredFaxSource is { } acquisition && (editingSource is not null ||
            acquisition.Capture.Facts.Origin != origin || acquisition.Capture.Facts.ActorId != actorId))
            throw new ArgumentException("Acquisition save source belongs to another scope or editing owner.");
        editingSource?.Validate();
        if (editingSource is not null && (editingSource.Source.Baseline.Origin != origin || editingSource.Source.Baseline.Properties.ActorId != actorId))
            throw new ArgumentException("Editing save source belongs to another scope.");
        acquisitionEditingSource?.Validate();
        if (acquisitionEditingSource is not null && (editingSource is not null ||
            defaults.AcquiredFaxSource is not { } original ||
            acquisitionEditingSource.Source.Acquisition.SourceId != original.SourceId ||
            acquisitionEditingSource.Source.Acquisition.Artifact != original.Artifact ||
            acquisitionEditingSource.Source.Acquisition.Capture.Facts != original.Capture.Facts))
            throw new ArgumentException("Acquisition editing source differs from the registered original.");
        this.editingSource = editingSource;
        this.acquisitionEditingSource = acquisitionEditingSource;
        if (editingSource is not null) Format = editingSource.Selection.Format;
        if (defaults.AcquiredFaxSource is { } faxSource)
        { Format = faxSource.Artifact.Format; Status = "Заполните реквизиты сохранения факса."; }
        if (acquisitionEditingSource is not null) Format = acquisitionEditingSource.Selection.Format;
        if (defaults.CaptureSource is { } captured) { Format = captured.Format; Status = "Проверьте реквизиты выбранного входящего файла."; }
        if (defaults.InitialSource is { } initialSource)
        { picked = initialSource; Format = initialSource.SuggestedFormat; Status = "Файл выбран. Проверьте реквизиты."; }
        LoadDefaultsCommand = new((_, ct) => LoadDefaultsAsync(ct), logger,
            _ => !closing && !DefaultsLoaded && State == DocumentSaveDialogState.Editing && !IsBusy);
        RefreshTypeCommand = new((_, ct) => RefreshTypeAsync(ct), logger, _ => CanEditRequisites && Input.Values.TypeId > 0);
        ReviewRequisitesCommand = new((_, ct) => ReviewRequisitesAsync(ct), logger, _ => CanEditRequisites);
        FindSimilarCommand = new((_, ct) => FindSimilarAsync(ct), logger,
            _ => CanEdit && RequisitesAccepted && defaults.Similar is not null);
        PickSourceCommand = new((_, ct) => PickAsync(ct), logger, _ => CanEdit && editingSource is null && defaults.AcquiredFaxSource is null && defaults.CaptureSource is null && defaults.InitialSource is null);
        SaveCommand = new((_, ct) => SaveAsync(ct), logger, _ => CanEdit && HasSource && RequisitesAccepted);
        RecoverCommand = new((_, ct) => RecoverAsync(ct), logger,
            _ => !closing && State == DocumentSaveDialogState.ReconciliationRequired && Result is not null && !IsBusy);
        PickSourceCommand.PropertyChanged += CommandChanged;
        SaveCommand.PropertyChanged += CommandChanged;
        RecoverCommand.PropertyChanged += CommandChanged;
        LoadDefaultsCommand.PropertyChanged += CommandChanged;
        RefreshTypeCommand.PropertyChanged += CommandChanged;
        ReviewRequisitesCommand.PropertyChanged += CommandChanged;
        FindSimilarCommand.PropertyChanged += CommandChanged;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Private raw input; UI edits replace the whole detached draft and never overwrite it with normalization.</summary>
    public DocumentPropertyDraft Input { get; private set; }
    /// <summary>Captured optional source choices; absent capture never invents Work/mail/form actions.</summary>
    public DocumentSavePostSaveOptions? PostSave { get; private set; }
    /// <summary>Explicit PDF/TIF output for the next action; choosing it performs no conversion.</summary>
    public EditingOutputFormat Format { get; private set; } = EditingOutputFormat.Tiff;
    /// <summary>Distinct lifecycle phase used to freeze input and expose recovery separately.</summary>
    public DocumentSaveDialogState State { get; private set; } = DocumentSaveDialogState.Editing;
    /// <summary>Concise safe user status, never a provider error, filename or document content.</summary>
    public string Status { get; private set; } = "Выберите файл документа.";
    /// <summary>Actual last result or lowest local uncertainty observation; only IsComplete of the expected backend completes this dialog.</summary>
    public DocumentSaveResult? Result { get; private set; }
    /// <summary>Confirmed detached requisites in capture-only mode; null on cancellation and never a save receipt.</summary>
    public DocumentSaveRequest? CapturedRequest { get; private set; }
    /// <summary>The outer acquisition owns the registered input and subsequent submission.</summary>
    public bool UsesCapturedSource => defaults.CaptureSource is not null;
    /// <summary>An unconsumed picker registration, shared graph or registered acquisition is available for this action.</summary>
    public bool HasSource => picked is not null || (editingSource is not null || defaults.AcquiredFaxSource is not null || defaults.CaptureSource is not null) && !editingSourceConsumed;
    /// <summary>The review borrows registered acquisition metadata; it cannot substitute a user-picked file.</summary>
    public bool UsesAcquiredFaxSource => defaults.AcquiredFaxSource is not null;
    /// <summary>Actual transfer time for the separate scan label, never the editable document date.</summary>
    public DateTime? FaxTransferEndedAt => defaults.AcquiredFaxSource?.Capture.Facts.TransferEndedAt;
    /// <summary>This dialog borrows an exact shared editing graph; it cannot substitute a picked local file.</summary>
    public bool UsesEditingSource => editingSource is not null || acquisitionEditingSource is not null;
    /// <summary>Captured optional paper-original location; it is not a filesystem archive path or authority.</summary>
    public int? OriginalStorageId { get; private set; }
    /// <summary>Complete private ordered base/result targets and baselines; changed targets require current admission.</summary>
    public ImmutableArray<DocumentSaveLink> Links { get; private set; } = [];
    /// <summary>Explicit stand provenance shown at entry; it cannot grant native save/checkpoint permission.</summary>
    public bool IsSimulator => backend == DocumentSaveBackend.SimulatorArchive;
    /// <summary>True until the owning command actually completes, including picker and confirmation close.</summary>
    public bool IsBusy => PickSourceCommand.IsRunning || SaveCommand.IsRunning || RecoverCommand.IsRunning ||
        LoadDefaultsCommand.IsRunning || RefreshTypeCommand.IsRunning || ReviewRequisitesCommand.IsRunning || FindSimilarCommand.IsRunning;
    /// <summary>Permits raw draft changes only while idle, excluding unknown outcomes and shutdown.</summary>
    public bool CanEdit => !closing && DefaultsLoaded && State == DocumentSaveDialogState.Editing && !IsBusy;
    /// <summary>Owns one picker and transfers only a validated opaque registration to this dialog.</summary>
    public AsyncUiCommand PickSourceCommand { get; }
    /// <summary>Owns exact creation review/confirmation and one accepted file-save request.</summary>
    public AsyncUiCommand SaveCommand { get; }
    /// <summary>Observes the last known operation identity; never resubmits its source request.</summary>
    public AsyncUiCommand RecoverCommand { get; }

    /// <summary>Accepts user edits only while idle; never changes a draft already captured by review or dispatch.</summary>
    public void UpdateInput(DocumentPropertyDraft input)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(input.Values);
        if (!CanEditRequisites) return;
        if (Input.Values.TypeId != input.Values.TypeId) TypeOptions = null;
        Input = input; ClearRequisites(); Changed();
    }
    /// <summary>Captures an explicit output choice for the next accepted action; no conversion or file IO here.</summary>
    public void ChooseFormat(EditingOutputFormat format)
    { if (!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException(nameof(format)); if (!CanEdit) return; Format = format; Changed(); }
    /// <summary>Captures source checkbox choices without writing settings or starting optional actions.</summary>
    public void UpdatePostSave(DocumentSavePostSaveOptions? options)
    {
        options?.Validate(); if (!CanEdit) return;
        if (defaults.MessageRequired && options is { Choices.CanChooseMessage: true } || options is { ReturnToSource: true } && !Links.IsEmpty)
            throw new ArgumentException("Message choice is forced for this route.");
        PostSave = options; Changed();
    }
    /// <summary>Captures a paper-original directory identity; current provider facts are rechecked before save.</summary>
    public void ChooseOriginalStorage(int? value)
    { if (value is <= 0) throw new ArgumentOutOfRangeException(nameof(value)); if (!CanEdit) return; OriginalStorageId = value; Changed(); }
    /// <summary>Captures complete direct-link targets without query/write or converting a field relationship to a general link.</summary>
    public void UpdateLinks(ImmutableArray<DocumentSaveLink> values)
    {
        if (!CanEdit) return;
        if (values.IsDefault || values.Length > 1024 || values.Any(x => x is null || x.Target is null ||
            x.Target.DocumentId <= 0 || x.Target.Origin != origin || x.Baseline is null ||
            x.Baseline.ActorId != actorId || x.Baseline.DocumentId != x.Target.DocumentId ||
            x.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || x.FieldId is <= 0) ||
            values.Select(x => (x.Target.DocumentId, x.Direction, x.FieldId)).Distinct().Count() != values.Length ||
            !values.IsEmpty && PostSave is { ReturnToSource: true })
            throw new ArgumentException("Invalid captured creation links.");
        Links = values; Changed();
    }
    /// <summary>Requests cooperative cancellation; owner close must still await observed command completion.</summary>
    public void CancelCurrent() => active?.Cancel();

    private async Task PickAsync(CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token); active = request;
        Set(DocumentSaveDialogState.ChoosingSource, "Выбор файла…");
        try
        {
            var selected = await interaction.PickSourceAsync(request.Token);
            if (selected is not null)
            {
                bool transferred = false;
                try
                {
                    request.Token.ThrowIfCancellationRequested();
                    if (selected.Registration is null || selected.Registration.Selection is not { Id: var id } || id == Guid.Empty ||
                        !Enum.IsDefined(selected.SuggestedFormat)) throw new InvalidDataException("Invalid opaque source choice.");
                    picked?.Registration.Dispose(); picked = selected; Format = selected.SuggestedFormat; transferred = true;
                }
                finally { if (!transferred) selected.Registration?.Dispose(); }
            }
            Set(DocumentSaveDialogState.Editing, picked is null ? "Файл не выбран." : "Файл выбран. Проверьте реквизиты.");
        }
        catch (OperationCanceledException) { Set(DocumentSaveDialogState.Editing, "Выбор файла отменён."); }
        catch (Exception error) { Failure(error); Set(DocumentSaveDialogState.Editing, "Не удалось выбрать файл."); }
        finally { active = null; Changed(); }
    }

    /// <summary>Captures one raw draft, verifies current decisions, then awaits the single coordinator action with retained source ownership.</summary>
    private async Task SaveAsync(CancellationToken token)
    {
        var choice = picked;
        if (!HasSource) return;
        var input = Input; var format = Format; var options = PostSave; var links = Links; var storage = OriginalStorageId;
        Guid operation = defaults.CaptureSource?.OperationId ?? defaults.CaptureFaxOperationId ?? Guid.NewGuid(); bool submitted = false;
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.Reviewing, "Проверка реквизитов…");
        try
        {
            RequireInitialSourceCurrent();
            var type = await defaults.Types.ReadAsync(actorId, input.Values.TypeId, request.Token);
            if (type is null || type != reviewedType)
            { ClearRequisites(); Set(DocumentSaveDialogState.Editing, "Настройки типа изменились. Проверьте реквизиты ещё раз."); return; }
            var candidate = await review.ReviewAsync(operation, actorId, input, request.Token);
            if (candidate is null) { ClearRequisites(); Set(DocumentSaveDialogState.Editing, "Тип документа или выбранные лица недоступны."); return; }
            if (!candidate.Validation.IsValid) { ClearRequisites(); Set(DocumentSaveDialogState.Editing, Blocking(candidate.Validation.Errors)); return; }
            var warnings = candidate.Validation.Confirmations;
            if (!warnings.SequenceEqual(acceptedWarnings))
            { ClearRequisites(); Set(DocumentSaveDialogState.Editing, "Условия изменились. Проверьте реквизиты ещё раз."); return; }
            var current = await review.RecheckAsync(candidate, warnings, request.Token);
            if (!current.IsApproved || current.Review is null)
            { ClearRequisites(); Set(DocumentSaveDialogState.Editing, "Условия изменились. Проверьте реквизиты ещё раз."); return; }
            request.Token.ThrowIfCancellationRequested();
            RequireInitialSourceCurrent();
            var intent = new DocumentSaveIntent(DocumentSaveMode.NewDocument, archiveId, null, null, null, true, storage,
                current.Review.Validation.Candidate);
            DocumentSaveSource source = (DocumentSaveSource?)acquisitionEditingSource?.Source ??
                (DocumentSaveSource?)defaults.AcquiredFaxSource ?? (DocumentSaveSource?)editingSource?.Source ??
                defaults.CaptureSource?.Source ??
                new LocalDocumentSaveSource(choice!.Registration.Selection);
            var recipe = acquisitionEditingSource?.Selection ?? editingSource?.Selection;
            var output = recipe is null ? new DocumentSaveSelection(format, [], []) : recipe with
            { Format = format, Options = recipe.Options is { } policies ? policies with { Format = format } : null };
            var save = new DocumentSaveRequest(operation, actorId, origin, null, source, intent,
                output, links, defaults.AcquiredFaxSource?.Capture.Facts.Fax, warnings)
            { PostSave = options };
            save.Validate();
            if (defaults.CaptureSource is not null || defaults.CaptureFaxOperationId is not null)
            {
                CapturedRequest = save;
                Set(DocumentSaveDialogState.Captured, "Реквизиты подтверждены. Сохранение продолжится в исходном окне.");
                return;
            }
            submittedOperation = operation; submittedRequired = save.Required;
            Set(DocumentSaveDialogState.Saving, "Сохранение документа…"); submitted = true;
            Accept(await saves.SubmitAsync(save, request.Token));
        }
        catch (OperationCanceledException)
        {
            if (submitted) Unknown(operation);
            else Set(DocumentSaveDialogState.Editing, "Сохранение отменено.");
        }
        catch (DocumentSaveOperationException error) when (!submitted && error.Issue == DocumentSaveIssue.Conflict)
        { Set(DocumentSaveDialogState.Editing, "Редакция изображения изменилась. Закройте форму и повторите сохранение из редактора."); }
        catch (Exception error)
        {
            Failure(error);
            if (submitted) Unknown(operation);
            else Set(DocumentSaveDialogState.Editing, "Не удалось проверить реквизиты.");
        }
        finally
        {
            if (submitted) { choice?.Registration.Dispose(); picked = null; editingSourceConsumed = true; }
            active = null; Changed();
        }
    }

    private void RequireInitialSourceCurrent()
    {
        if (defaults.IsInitialSourceCurrent is { } current && !current())
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
    }

    /// <summary>Observes the same known operation only; no original user request is reconstructed or resent.</summary>
    private async Task RecoverAsync(CancellationToken token)
    {
        if (Result is not { } previous) return;
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.Recovering, "Проверка результата сохранения…");
        try { Accept(await saves.RecoverAsync(previous.OperationId, request.Token)); }
        catch (OperationCanceledException) { Set(DocumentSaveDialogState.ReconciliationRequired, "Проверка отменена. Повторная отправка запрещена."); }
        catch (Exception error) { Failure(error); Set(DocumentSaveDialogState.ReconciliationRequired, "Результат не подтверждён. Повторная отправка запрещена."); }
        finally { active = null; Changed(); }
    }

    /// <summary>Publishes only verified complete expected-backend success; all uncertain/partial results keep recovery-only state.</summary>
    private void Accept(DocumentSaveResult result)
    {
        bool recovering = State == DocumentSaveDialogState.Recovering;
        Result = result;
        if (recovering && result.OperationId == submittedOperation && result.Phase == DocumentSavePhase.Accepted &&
            result.Identities is null && result.Issue == DocumentSaveIssue.ReconciliationRequired && result.Required == DocumentSaveRequiredSteps.None)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Запись операции не найдена. Нужна сверка результата."); return; }
        if (result.Backend != backend || submittedOperation != result.OperationId || result.Required != submittedRequired)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Источник результата не подтверждён."); return; }
        if (result.CleanupRequired)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Результат сохранения получен. Освобождение рабочих файлов не завершено; повторите проверку."); return; }
        if (result.IsComplete)
        { Set(DocumentSaveDialogState.Completed, result.FollowUpIssues.IsEmpty ? "Документ сохранён." : "Документ сохранён. Дополнительные действия завершены не полностью."); return; }
        if (recovering && result.Outcome == DocumentSaveOutcome.NotStarted && result.Phase == DocumentSavePhase.Accepted)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Запись операции не найдена. Нужна сверка результата."); return; }
        if (result.Outcome == DocumentSaveOutcome.OutcomeUnknown || result.Phase is DocumentSavePhase.DispatchIntent or DocumentSavePhase.ServerReturned or
            DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Результат сохранения не подтверждён. Выполните проверку."); return; }
        Set(DocumentSaveDialogState.Editing, result.Issue == DocumentSaveIssue.CapabilityUnavailable
            ? "Сохранение в выбранный архив пока недоступно." : "Документ не сохранён. Проверьте данные и заново выберите файл.");
    }

    /// <summary>Retains only the local operation identity after an unexpected submitted-task failure; no fake saved identity is invented.</summary>
    private void Unknown(Guid operation)
    {
        // Accepted is the lowest local observation, not a fabricated durable DispatchIntent or server effect.
        Result = new(operation, DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.Accepted, null,
            submittedRequired, DocumentSaveRequiredSteps.None, DocumentSaveIssue.ReconciliationRequired, [])
        { Backend = backend };
        Set(DocumentSaveDialogState.ReconciliationRequired, "Результат сохранения не подтверждён. Выполните проверку.");
    }
    private static string Blocking(ImmutableArray<DocumentPropertyIssue> errors) => errors.Contains(DocumentPropertyIssue.MissingPersons)
        ? "Выберите хотя бы одно лицо." : errors.Contains(DocumentPropertyIssue.InvalidType) ? "Выберите тип документа."
        : errors.Contains(DocumentPropertyIssue.InvalidPersons) ? "Проверьте выбранные лица."
        : errors.Contains(DocumentPropertyIssue.FieldTooLong) ? "Сократите слишком длинные реквизиты." : "Проверьте реквизиты документа.";
    private void Failure(Exception error) { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Save dialog failed with {ExceptionType}", error.GetType().Name); } catch { } }
    private void Set(DocumentSaveDialogState state, string status)
    { if (closing) return; State = state; Status = status; Changed(); }
    private void Changed()
    {
        PickSourceCommand.NotifyCanExecuteChanged(); SaveCommand.NotifyCanExecuteChanged(); RecoverCommand.NotifyCanExecuteChanged();
        LoadDefaultsCommand.NotifyCanExecuteChanged(); RefreshTypeCommand.NotifyCanExecuteChanged();
        ReviewRequisitesCommand.NotifyCanExecuteChanged(); FindSimilarCommand.NotifyCanExecuteChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
    /// <summary>Publishes busy/input availability after actual command completion, without a requery timer.</summary>
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();

    /// <summary>Cancels/drains only this view's commands and unused selection; durable save evidence remains adapter-owned.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null) return new(shutdown);
        // Install the shared observation before cancellation/command notifications can reenter window close.
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shutdown = completion.Task;
        _ = DrainObservedAsync(completion);
        return new(shutdown);
    }
    /// <summary>Owns the sole drain and translates every failure into the already published observation task.</summary>
    private async Task DrainObservedAsync(TaskCompletionSource completion)
    {
        try { await DrainAsync(); completion.TrySetResult(); }
        catch (Exception error) { completion.TrySetException(error); }
    }
    private async Task DrainAsync()
    {
        closing = true; active?.Cancel();
        await Task.WhenAll(PickSourceCommand.DisposeAsync().AsTask(), SaveCommand.DisposeAsync().AsTask(), RecoverCommand.DisposeAsync().AsTask(),
            LoadDefaultsCommand.DisposeAsync().AsTask(), RefreshTypeCommand.DisposeAsync().AsTask(),
            ReviewRequisitesCommand.DisposeAsync().AsTask(), FindSimilarCommand.DisposeAsync().AsTask());
        PickSourceCommand.PropertyChanged -= CommandChanged; SaveCommand.PropertyChanged -= CommandChanged; RecoverCommand.PropertyChanged -= CommandChanged;
        LoadDefaultsCommand.PropertyChanged -= CommandChanged; RefreshTypeCommand.PropertyChanged -= CommandChanged;
        ReviewRequisitesCommand.PropertyChanged -= CommandChanged; FindSimilarCommand.PropertyChanged -= CommandChanged;
        picked?.Registration.Dispose(); picked = null; State = DocumentSaveDialogState.Closed; Changed();
    }
}
