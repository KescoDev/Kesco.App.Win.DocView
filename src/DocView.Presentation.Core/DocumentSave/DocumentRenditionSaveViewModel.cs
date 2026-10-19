using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Дополнительная собственная проверка точной цели представления и затронутых черновиков перед окончательным повторным допуском.</summary>
/// <remarks>The desktop adapter confirms replacement consequences and reviews only affected editors.
/// Cancel preserves drafts; this port grants no file, catalog or native authority. Calls are awaited
/// by the rendition command under its finite deadline, before the one-shot coordinator submission.</remarks>
public interface IDocumentRenditionSaveInteraction : IDocumentSaveInteraction
{
    /// <summary>Проверяет неизменяемые цель и действие; возвращает false при отказе или отмене закрытия любого затронутого редактора.</summary>
    Task<bool> ReviewRenditionAsync(DocumentSaveRequest captured, CancellationToken token);
}

/// <summary>Независимое однократное состояние проверки и сохранения точного представления существующего документа или замены.</summary>
/// <remarks>Composition captures mode, full source/destination/link baselines and stable page/output choices
/// before opening this dialog. Current admission is checked before and after explicit warnings. One observed
/// command submits the original operation once; unknown/partial outcome exposes read-only exact-ID recovery.
/// No target substitution, new-document fallback, graph checkpoint, acquisition cleanup or native follow-up
/// occurs here. Close cancels/joins its finite tasks and disposes only a transferred local import registration.</remarks>
public sealed class DocumentRenditionSaveViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentSaveCoordinator saves;
    private readonly IDocumentSaveAdmission admission;
    private readonly IDocumentSaveInteraction interaction;
    private readonly ILogger logger;
    private readonly DocumentSaveBackend backend;
    private readonly bool captureOnly;
    private IEditingImportRegistration? sourceRegistration;
    private CancellationTokenSource? active;
    private Task? shutdown;
    private bool closing, submitted;

    /// <summary>Фиксирует одно действие над существующей целью без ввода-вывода; действительная локальная регистрация передаётся этому владельцу.</summary>
    public DocumentRenditionSaveViewModel(DocumentSaveRequest captured, DocumentSaveBackend backend,
        IDocumentSaveAdmission admission, DocumentSaveCoordinator saves, IDocumentSaveInteraction interaction,
        ILogger<DocumentRenditionSaveViewModel> logger, IEditingImportRegistration? sourceRegistration = null, bool captureOnly = false)
    {
        ArgumentNullException.ThrowIfNull(captured); captured.Validate();
        if (!Enum.IsDefined(backend) || captured.Intent.Mode == DocumentSaveMode.NewDocument ||
            captured.DestinationOrigin is null ||
            (backend == DocumentSaveBackend.SimulatorArchive) != (captured.DestinationOrigin is SimulatorDocumentContext) ||
            captured.Source is LocalDocumentSaveSource local && !captureOnly && sourceRegistration?.Selection != local.Selection ||
            captureOnly && (captured.Source is not LocalDocumentSaveSource || sourceRegistration is not null) ||
            captured.Source is EditingDocumentSaveSource && sourceRegistration is not null)
            throw new ArgumentException("Invalid rendition dialog capture.");
        if (captured.DestinationOrigin is SimulatorDocumentContext stand &&
            (stand.ActorId != captured.ActorId || captured.Links.Any(x => x.Target.Origin != stand) ||
                captured.Source is EditingDocumentSaveSource edit && edit.Baseline.Origin != stand) ||
            captured.DestinationOrigin is not SimulatorDocumentContext &&
            (captured.Links.Any(x => x.Target.Origin is SimulatorDocumentContext) ||
                captured.Source is EditingDocumentSaveSource native && native.Baseline.Origin is SimulatorDocumentContext))
            throw new ArgumentException("Mixed rendition save origins.");
        Captured = captured; this.backend = backend;
        this.admission = admission ?? throw new ArgumentNullException(nameof(admission));
        this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.sourceRegistration = sourceRegistration;
        this.captureOnly = captureOnly;
        SaveCommand = new((_, ct) => SaveAsync(ct), logger, _ => CanSubmit);
        RecoverCommand = new((_, ct) => RecoverAsync(ct), logger,
            _ => !closing && !IsBusy && State == DocumentSaveDialogState.ReconciliationRequired && Result is not null);
        SaveCommand.PropertyChanged += CommandChanged; RecoverCommand.PropertyChanged += CommandChanged;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Неизменяемое частное действие окна; реквизиты не являются изменяемым вводом сохранения свойств.</summary>
    public DocumentSaveRequest Captured { get; private set; }
    /// <summary>Проверенный запрос получения без передачи владения; только внешний владелец источника вправе отправить его и освободить регистрацию.</summary>
    public DocumentSaveRequest? CapturedRequest { get; private set; }
    /// <summary>Явный выбор исходного хранилища нового изображения; null сохраняет исходное значение RPC по умолчанию. Фиксируется перед допуском.</summary>
    public int? OriginalStorageId
    {
        get => Captured.Intent.OriginalStorageId;
        set
        {
            if (value == OriginalStorageId) return;
            if (!CanSubmit || Captured.Intent.Mode == DocumentSaveMode.ReplaceImage || value is <= 0)
                throw new InvalidOperationException("Original storage cannot change for this capture.");
            Captured = Captured with { Intent = Captured.Intent with { OriginalStorageId = value } };
            Captured.Validate(); Changed();
        }
    }
    /// <summary>Явный выбор основного изображения, изменяемый только до начала проверки; полномочия цели и источника не меняются.</summary>
    public bool MakeMain
    {
        get => Captured.Intent.MakeMain;
        set
        {
            if (value == MakeMain) return;
            if (!CanSubmit) throw new InvalidOperationException("Rendition choices are frozen during review or after submission.");
            Captured = Captured with { Intent = Captured.Intent with { MakeMain = value } };
            Captured.Validate(); Changed();
        }
    }
    /// <summary>Состояние жизненного цикла; неопределённость отделена от редактируемого и успешного состояний.</summary>
    public DocumentSaveDialogState State { get; private set; } = DocumentSaveDialogState.Editing;
    /// <summary>Краткое безопасное состояние для пользователя без текста исключений поставщика и содержимого источника.</summary>
    public string Status { get; private set; } = "Проверьте параметры сохранения изображения.";
    /// <summary>Фактический ответ или наиболее раннее локальное наблюдение неопределённости точной операции.</summary>
    public DocumentSaveResult? Result { get; private set; }
    /// <summary>Истина до фактически наблюдаемого завершения команды, включая подтверждение или закрытие при отмене.</summary>
    public bool IsBusy => SaveCommand.IsRunning || RecoverCommand.IsRunning;
    /// <summary>Допускается только одна отправка; завершённая ошибка до отправки требует вновь зафиксированного окна.</summary>
    public bool CanSubmit => !closing && !submitted && !IsBusy && State == DocumentSaveDialogState.Editing;
    /// <summary>Ожидаемое явное происхождение из имитатора; модель не создаёт контрольную точку собственного черновика.</summary>
    public bool IsSimulator => backend == DocumentSaveBackend.SimulatorArchive;
    /// <summary>Владеет точным текущим допуском, подтверждением предупреждений и единственной принятой отправкой координатору.</summary>
    public AsyncUiCommand SaveCommand { get; }
    /// <summary>Наблюдает зафиксированный идентификатор операции без реконструкции или повторного выполнения запроса.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Запрашивает согласованную отмену; закрытие владельца всё равно ожидает фактического завершения команды.</summary>
    public void CancelCurrent() => active?.Cancel();

    private async Task SaveAsync(CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.Reviewing, "Проверка условий сохранения…");
        try
        {
            var candidate = Captured with { Confirmations = [] };
            var first = await admission.CheckAsync(candidate, request.Token);
            candidate = candidate with { Confirmations = first.RequiredConfirmations };
            var issue = first.Check(candidate);
            if (first.Backend != backend || issue != DocumentSaveIssue.None)
            { Set(DocumentSaveDialogState.Editing, Refusal(issue)); return; }
            if (!candidate.Confirmations.IsEmpty)
            {
                Set(DocumentSaveDialogState.Confirming, "Подтвердите условия сохранения.");
                if (!await interaction.ConfirmAsync(candidate.Confirmations, request.Token))
                { Set(DocumentSaveDialogState.Editing, "Сохранение отменено."); return; }
            }
            if (interaction is IDocumentRenditionSaveInteraction rendition &&
                !await rendition.ReviewRenditionAsync(candidate, request.Token))
            { Set(DocumentSaveDialogState.Editing, "Сохранение отменено. Черновик не изменён."); return; }
            var current = await admission.CheckAsync(candidate, request.Token);
            if (current.Backend != backend || current.Check(candidate) != DocumentSaveIssue.None ||
                !current.RequiredConfirmations.SequenceEqual(candidate.Confirmations))
            { Set(DocumentSaveDialogState.Editing, "Условия изменились. Заново откройте сохранение изображения."); return; }
            request.Token.ThrowIfCancellationRequested(); candidate.Validate();
            if (captureOnly)
            {
                CapturedRequest = candidate; submitted = true;
                Set(DocumentSaveDialogState.Captured, "Параметры подтверждены. Сохранение продолжится в исходном окне.");
                return;
            }
            Set(DocumentSaveDialogState.Saving, "Сохранение изображения…"); submitted = true;
            Accept(await saves.SubmitAsync(candidate, request.Token));
        }
        catch (OperationCanceledException)
        { if (submitted) Unknown(); else Set(DocumentSaveDialogState.Editing, "Сохранение отменено."); }
        catch (Exception error)
        { Failure(error); if (submitted) Unknown(); else Set(DocumentSaveDialogState.Editing, "Не удалось проверить условия сохранения."); }
        finally
        {
            try { if (submitted) { sourceRegistration?.Dispose(); sourceRegistration = null; } }
            finally { active = null; Changed(); }
        }
    }

    private async Task RecoverAsync(CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.Recovering, "Проверка результата сохранения…");
        try { Accept(await saves.RecoverAsync(Captured.OperationId, request.Token)); }
        catch (OperationCanceledException) { Set(DocumentSaveDialogState.ReconciliationRequired, "Проверка отменена. Повторная отправка запрещена."); }
        catch (Exception error) { Failure(error); Set(DocumentSaveDialogState.ReconciliationRequired, "Результат не подтверждён. Повторная отправка запрещена."); }
        finally { active = null; Changed(); }
    }

    /// <summary>Проверяет фактические идентификаторы операции, механизма, обязательных и известных целей перед показом полного успеха.</summary>
    private void Accept(DocumentSaveResult result)
    {
        bool recovering = State == DocumentSaveDialogState.Recovering;
        if (recovering && result.OperationId == Captured.OperationId && result.Phase == DocumentSavePhase.Accepted &&
            result.Identities is null && result.Issue == DocumentSaveIssue.ReconciliationRequired && result.Required == DocumentSaveRequiredSteps.None)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Запись операции не найдена. Нужна сверка результата."); return; }
        if (result.OperationId != Captured.OperationId || result.Backend != backend || result.Required != Captured.Required ||
            result.Identities is { } ids && (ids.DocumentId != Captured.Intent.DocumentId ||
                Captured.Intent.ImageId is { } imageId && imageId != ids.ImageId) ||
            recovering && Result is { } previous &&
                (previous.Identities is not null && result.Identities != previous.Identities ||
                    (result.Completed & previous.Completed) != previous.Completed))
        {
            if (Result is null) Unknown();
            Set(DocumentSaveDialogState.ReconciliationRequired, "Источник результата не подтверждён."); return;
        }
        Result = result;
        if (result.CleanupRequired)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Результат сохранения получен. Освобождение рабочих файлов не завершено; повторите проверку."); return; }
        if (result.IsComplete)
        { Set(DocumentSaveDialogState.Completed, result.FollowUpIssues.IsEmpty ? "Изображение сохранено." : "Изображение сохранено. Дополнительные действия завершены не полностью."); return; }
        if (recovering && result.Outcome == DocumentSaveOutcome.NotStarted && result.Phase == DocumentSavePhase.Accepted ||
            result.Outcome == DocumentSaveOutcome.OutcomeUnknown || result.Phase is DocumentSavePhase.DispatchIntent or DocumentSavePhase.ServerReturned or
                DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed)
        { Set(DocumentSaveDialogState.ReconciliationRequired, "Результат не подтверждён. Выполните проверку сохранения."); return; }
        Set(DocumentSaveDialogState.Editing, "Изображение не сохранено. Заново откройте сохранение с актуальными данными.");
    }

    private void Unknown()
    {
        Result ??= new(Captured.OperationId, DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.Accepted, null,
            Captured.Required, DocumentSaveRequiredSteps.None, DocumentSaveIssue.ReconciliationRequired, [])
        { Backend = backend };
        Set(DocumentSaveDialogState.ReconciliationRequired, "Результат не подтверждён. Выполните проверку сохранения.");
    }
    private static string Refusal(DocumentSaveIssue issue) => issue == DocumentSaveIssue.CapabilityUnavailable
        ? "Этот способ сохранения пока недоступен." : issue == DocumentSaveIssue.Denied
        ? "Нет прав для сохранения изображения." : "Условия изменились. Заново откройте сохранение изображения.";
    private void Failure(Exception error) { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Rendition save dialog failed with {ExceptionType}", error.GetType().Name); } catch { } }
    private void Set(DocumentSaveDialogState state, string status)
    { if (closing) return; State = state; Status = status; Changed(); }
    private void Changed()
    { SaveCommand.NotifyCanExecuteChanged(); RecoverCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();

    /// <summary>Публикует одно наблюдение закрытия с поддержкой повторного входа, затем отменяет и ожидает только это окно и регистрацию источника.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is { IsCompleted: true } && State != DocumentSaveDialogState.Closed) shutdown = null;
        if (shutdown is not null) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainObservedAsync(completion); return new(shutdown);
    }
    private async Task DrainObservedAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true; active?.Cancel();
            await Task.WhenAll(SaveCommand.DisposeAsync().AsTask(), RecoverCommand.DisposeAsync().AsTask());
            SaveCommand.PropertyChanged -= CommandChanged; RecoverCommand.PropertyChanged -= CommandChanged;
            sourceRegistration?.Dispose(); sourceRegistration = null; State = DocumentSaveDialogState.Closed; Changed(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
