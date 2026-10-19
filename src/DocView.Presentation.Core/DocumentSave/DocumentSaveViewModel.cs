using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Переносимое состояние проверки и сохранения нового документа по правилам AddDBDoc, независимое от WPF, файлов и поставщиков базы данных.</summary>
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

    /// <summary>Фиксирует явную область собственного механизма или имитатора того же каталога; исходный файл и рабочий процесс не открываются.</summary>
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
        LoadDefaultsCommand = new((_, ct) => LoadDefaultsAsync(ct), logger,
            _ => !closing && !DefaultsLoaded && State == DocumentSaveDialogState.Editing && !IsBusy);
        RefreshTypeCommand = new((_, ct) => RefreshTypeAsync(ct), logger, _ => CanEditRequisites && Input.Values.TypeId > 0);
        ReviewRequisitesCommand = new((_, ct) => ReviewRequisitesAsync(ct), logger, _ => CanEditRequisites);
        FindSimilarCommand = new((_, ct) => FindSimilarAsync(ct), logger,
            _ => CanEdit && RequisitesAccepted && defaults.Similar is not null);
        PickSourceCommand = new((_, ct) => PickAsync(ct), logger, _ => CanEdit && editingSource is null && defaults.AcquiredFaxSource is null && defaults.CaptureSource is null);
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
    /// <summary>Закрытый исходный ввод; изменения интерфейса заменяют весь отдельный черновик и никогда не перезаписывают его нормализованными данными.</summary>
    public DocumentPropertyDraft Input { get; private set; }
    /// <summary>Зафиксированные необязательные действия источника; отсутствие фиксации не создаёт действий заданий, почты или форм.</summary>
    public DocumentSavePostSaveOptions? PostSave { get; private set; }
    /// <summary>Явный формат PDF/TIF следующего действия; выбор не выполняет преобразования.</summary>
    public EditingOutputFormat Format { get; private set; } = EditingOutputFormat.Tiff;
    /// <summary>Отдельная фаза жизненного цикла для блокировки ввода и отдельного предоставления восстановления.</summary>
    public DocumentSaveDialogState State { get; private set; } = DocumentSaveDialogState.Editing;
    /// <summary>Краткое безопасное состояние для пользователя без ошибки поставщика, имени файла или содержимого документа.</summary>
    public string Status { get; private set; } = "Выберите файл документа.";
    /// <summary>Фактический последний результат или минимальное локальное наблюдение неопределённости; диалог завершается только при IsComplete ожидаемого механизма.</summary>
    public DocumentSaveResult? Result { get; private set; }
    /// <summary>Подтверждённые отдельные реквизиты в режиме одной фиксации; null при отмене, никогда не подтверждение сохранения.</summary>
    public DocumentSaveRequest? CapturedRequest { get; private set; }
    /// <summary>Внешний процесс получения владеет зарегистрированным вводом и последующей отправкой.</summary>
    public bool UsesCapturedSource => defaults.CaptureSource is not null;
    /// <summary>Для действия доступна неиспользованная регистрация выбора, общий граф или зарегистрированное получение.</summary>
    public bool HasSource => picked is not null || (editingSource is not null || defaults.AcquiredFaxSource is not null || defaults.CaptureSource is not null) && !editingSourceConsumed;
    /// <summary>Проверка заимствует метаданные зарегистрированного получения и не может заменить их выбранным пользователем файлом.</summary>
    public bool UsesAcquiredFaxSource => defaults.AcquiredFaxSource is not null;
    /// <summary>Фактическое время передачи для отдельной подписи сканирования, а не редактируемая дата документа.</summary>
    public DateTime? FaxTransferEndedAt => defaults.AcquiredFaxSource?.Capture.Facts.TransferEndedAt;
    /// <summary>Диалог заимствует точный общий граф редактирования и не может заменить его выбранным локальным файлом.</summary>
    public bool UsesEditingSource => editingSource is not null || acquisitionEditingSource is not null;
    /// <summary>Зафиксированное необязательное местоположение бумажного оригинала; не путь файлового архива и не полномочие.</summary>
    public int? OriginalStorageId { get; private set; }
    /// <summary>Полные закрытые упорядоченные цели оснований и результатов с исходными состояниями; изменение целей требует актуального допуска.</summary>
    public ImmutableArray<DocumentSaveLink> Links { get; private set; } = [];
    /// <summary>Явные сведения о происхождении стенда при открытии; не дают разрешений собственного механизма на сохранение или контрольную точку.</summary>
    public bool IsSimulator => backend == DocumentSaveBackend.SimulatorArchive;
    /// <summary>Истина до фактического завершения команды владельца, включая закрытие выбора и подтверждения.</summary>
    public bool IsBusy => PickSourceCommand.IsRunning || SaveCommand.IsRunning || RecoverCommand.IsRunning ||
        LoadDefaultsCommand.IsRunning || RefreshTypeCommand.IsRunning || ReviewRequisitesCommand.IsRunning || FindSimilarCommand.IsRunning;
    /// <summary>Разрешает менять исходный черновик только в покое, исключая неизвестные результаты и завершение работы.</summary>
    public bool CanEdit => !closing && DefaultsLoaded && State == DocumentSaveDialogState.Editing && !IsBusy;
    /// <summary>Владеет одной формой выбора и передаёт диалогу только проверенную непрозрачную регистрацию.</summary>
    public AsyncUiCommand PickSourceCommand { get; }
    /// <summary>Владеет точной проверкой и подтверждением создания и одним принятым запросом сохранения файла.</summary>
    public AsyncUiCommand SaveCommand { get; }
    /// <summary>Наблюдает последний известный идентификатор операции; никогда не отправляет её исходный запрос повторно.</summary>
    public AsyncUiCommand RecoverCommand { get; }

    /// <summary>Принимает изменения пользователя только в покое; не меняет черновик, уже зафиксированный проверкой или отправкой.</summary>
    public void UpdateInput(DocumentPropertyDraft input)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(input.Values);
        if (!CanEditRequisites) return;
        if (Input.Values.TypeId != input.Values.TypeId) TypeOptions = null;
        Input = input; ClearRequisites(); Changed();
    }
    /// <summary>Фиксирует явный формат вывода для следующего принятого действия; здесь нет преобразования или файлового ввода-вывода.</summary>
    public void ChooseFormat(EditingOutputFormat format)
    { if (!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException(nameof(format)); if (!CanEdit) return; Format = format; Changed(); }
    /// <summary>Фиксирует флажки действий источника без записи настроек и запуска необязательных действий.</summary>
    public void UpdatePostSave(DocumentSavePostSaveOptions? options)
    {
        options?.Validate(); if (!CanEdit) return;
        if (defaults.MessageRequired && options is { Choices.CanChooseMessage: true } || options is { ReturnToSource: true } && !Links.IsEmpty)
            throw new ArgumentException("Message choice is forced for this route.");
        PostSave = options; Changed();
    }
    /// <summary>Фиксирует идентификатор каталога бумажного оригинала; текущие сведения поставщика повторно проверяются до сохранения.</summary>
    public void ChooseOriginalStorage(int? value)
    { if (value is <= 0) throw new ArgumentOutOfRangeException(nameof(value)); if (!CanEdit) return; OriginalStorageId = value; Changed(); }
    /// <summary>Фиксирует полные цели прямых связей без запросов и записи и без преобразования полевой связи в общую.</summary>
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
    /// <summary>Запрашивает согласованную отмену; закрытие владельца всё равно должно дождаться наблюдаемого завершения команды.</summary>
    public void CancelCurrent() => active?.Cancel();

    private async Task PickAsync(CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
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

    /// <summary>Фиксирует один исходный черновик, проверяет актуальные решения и ожидает единственное действие координатора с сохранением владения источником.</summary>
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

    /// <summary>Наблюдает только ту же известную операцию; исходный пользовательский запрос не восстанавливается и не пересылается.</summary>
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

    /// <summary>Публикует только проверенный полный успех ожидаемого механизма; неопределённые и частичные результаты сохраняют режим одного восстановления.</summary>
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

    /// <summary>После неожиданной ошибки отправленной задачи сохраняет только локальный идентификатор операции; вымышленный идентификатор сохранённого результата не создаётся.</summary>
    private void Unknown(Guid operation)
    {
        // Accepted — минимальное локальное наблюдение, не выдуманное устойчивое DispatchIntent и не серверное действие.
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
    /// <summary>Публикует занятость и доступность ввода после фактического завершения команды без таймера повторного опроса.</summary>
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();

    /// <summary>Отменяет и завершает только команды этого представления и неиспользованный выбор; долговременные доказательства сохранения остаются у адаптера.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null) return new(shutdown);
        // Устанавливаем общее наблюдение до того, как уведомления отмены и команды смогут повторно войти в закрытие окна.
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shutdown = completion.Task;
        _ = DrainObservedAsync(completion);
        return new(shutdown);
    }
    /// <summary>Владеет единственным ожиданием завершения и передаёт каждую ошибку в уже опубликованную задачу наблюдения.</summary>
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
