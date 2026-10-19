using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Платформенные взаимодействия автономного сохранения и редактора без типов среды выполнения, поставщика или WPF.</summary>
/// <remarks>Methods/events run on the caller's serialized presentation context. Implementation owns child
/// windows and dependency disposal; ViewModel owns every request. Results are actual save observations,
/// never guessed success from positive IDs. No simulator receipt grants native workflow permission.</remarks>
public interface IDocumentSaveStandInteraction : IAsyncDisposable
{
    /// <summary>Отображаемый полученный материал сейчас позволяет зафиксировать SaveAll.</summary>
    bool CanSaveFax { get; }
    /// <summary>Текущий архивный редактор позволяет зафиксировать неполное подмножество, и никакой прежний остаток не ожидает решения.</summary>
    bool CanSavePart => false;
    /// <summary>Точное подтверждение завершённого сохранения подмножества содержит сохранённый остаток без принятого решения.</summary>
    bool CanOpenRemainder => false;
    /// <summary>Фактическое наблюдение подмножества, сохраняемое даже при ошибке очистки окна после отправки.</summary>
    DocumentSaveResult? SubsetResult => null;
    /// <summary>Последнее фактическое исходное наблюдение локального материала, факса или подмножества, зафиксированное до очистки дочернего окна; восстановление сохраняет его точную идентичность.</summary>
    DocumentSaveResult? SaveObservation => null;
    /// <summary>Для сопутствующего остатка подмножества ещё требуется явное решение, включая неизвестные первый или второй результаты и ошибку очистки.</summary>
    bool HasPendingRemainder => false;
    /// <summary>Текущее содержимое только для чтения, повторно загруженное после фактически завершённого автономного сохранения; не означает успеха или выдачи прав.</summary>
    DocumentContentSnapshot? CommittedContent => null;
    /// <summary>Инициализированная композиция остаётся доступной для новых действий.</summary>
    bool IsAvailable { get; }
    /// <summary>Текущая доступность изменилась в контексте представления владельца.</summary>
    event EventHandler? Changed;
    /// <summary>Открывает зависимости автономного режима без собственного исполнителя запросов базы данных.</summary>
    Task InitializeAsync(CancellationToken token);
    /// <summary>Владеет проверкой нового документа до фактического закрытия и возвращает наблюдаемый результат.</summary>
    Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token);
    /// <summary>Показывает зарегистрированный общий факс; false означает явную отмену выбора.</summary>
    Task<bool> OpenFaxAsync(CancellationToken token);
    /// <summary>Фиксирует отображаемый полученный материал и наблюдает проверку сохранения до фактического закрытия.</summary>
    Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token);
    /// <summary>Владеет проверкой представления существующей цели, разрешённой точным завершённым подтверждением стенда.</summary>
    Task<DocumentSaveResult?> SaveRenditionAsync(DocumentSaveResult original, bool printedForm, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Владеет проверкой представления или печатной формы для только что выбранной цели каталога, не создавая вымышленного подтверждения исходного сохранения.</summary>
    Task<DocumentSaveResult?> SaveSelectedRenditionAsync(bool printedForm, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Открывает только точное изображение из полного исходного подтверждения автономной операции.</summary>
    Task<bool> OpenSavedAsync(DocumentSaveResult original, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Владеет выбором постоянных страниц и существующей проверкой сохранения, удерживая фактический первый результат.</summary>
    Task<DocumentSaveResult?> SavePartAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Владеет решением об остатке точной первой операции; само закрытие его не отбрасывает.</summary>
    Task OpenRemainderAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Наблюдает восстановление точного результата; null означает отсутствие нового наблюдения координатора и сохраняет исторический дескриптор корневого владельца.</summary>
    Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token) => throw new NotSupportedException("Recovery view is unavailable.");
    /// <summary>Повторно открывает ту же зафиксированную область среды выполнения после проверки черновика; не отправляет содержимое и не обнаруживает операции.</summary>
    Task<bool> ReopenAsync(CancellationToken token) => throw new NotSupportedException("Runtime reopen is unavailable.");
    /// <summary>Разрешает общие черновики до завершения работы; отказ сохраняет их владельцев и окна.</summary>
    Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token);
    /// <summary>Точная текущая цель, выбранная ограниченным обозревателем стенда отдельно от восстановления операции.</summary>
    DocumentSaveTargetSelection? SelectedTarget => null;
    /// <summary>Действующий общий архивный редактор имеет текущий граф, позволяющий зафиксировать содержимое.</summary>
    bool CanSaveAll => false;
    /// <summary>Выбранное текущее изображение является точным источником действующего редактора для поддерживаемой автономной замены.</summary>
    bool CanReplaceImage => false;
    /// <summary>Последнее наблюдение удаления, сохранённое до ошибки очистки окна.</summary>
    DocumentImageDeletionResult? DeletionObservation => null;
    /// <summary>Владеет отложенным выбором цели; отмена сохраняет предыдущий выбор.</summary>
    Task<bool> ChooseTargetAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Открывает выбранное точное текущее изображение через общий узел редактирования.</summary>
    Task<bool> OpenTargetAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Один раз фиксирует все включённые страницы для сохранения нового документа или поддерживаемой замены того же изображения на стенде.</summary>
    Task<DocumentSaveResult?> SaveAllAsync(bool replace, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Владеет точным выбранным представлением удаления, подтверждением, резервированием и фактическим ответом.</summary>
    Task<DocumentImageDeletionResult?> DeleteTargetAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Повторно открывает исходный запрос удаления и наблюдает только точное историческое доказательство, не выполняя нового изменения.</summary>
    Task<DocumentImageDeletionResult?> RecoverDeletionAsync(DocumentImageDeletionResult original, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Проверка с подключением доступна; это не даёт недоступных полномочий изменения основных данных.</summary>
    bool CanReviewArchiveMutations => false;
    /// <summary>Проверяет точно выбранные цели и возвращает наблюдение только проверки без записи в архив.</summary>
    Task<DocumentArchiveReviewOutcome> ReviewArchiveMutationAsync(DocumentArchiveReviewKind kind, CancellationToken token) => throw new NotSupportedException();
}

/// <summary>Переносимые команды, состояние и повторяемое закрытие рабочего стола разработки, независимые от WPF и реализаций среды выполнения.</summary>
/// <remarks>One active command owns a fifteen-minute interaction scope. Close cancels/joins commands before
/// finite draft review and disposes composition only after approval. Refusal restores admission. Caller
/// owns tasks and closes the actual view only after success; no automatic source discard/checkpoint.</remarks>
public sealed partial class DocumentSaveStandViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IDocumentSaveStandInteraction interaction;
    private readonly ILogger logger;
    private CancellationTokenSource? active;
    private bool initialized, closing, closed;
    private Task<bool>? shutdown;

    /// <summary>Создаёт состояние, не открывая зависимостей и окон.</summary>
    public DocumentSaveStandViewModel(IDocumentSaveStandInteraction interaction, ILogger<DocumentSaveStandViewModel> logger)
    {
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction)); this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeCommand = Command(async ct => { await interaction.InitializeAsync(ct); initialized = true; Status = "Стенд подключён. Выберите действие."; }, () => !initialized);
        SaveLocalCommand = Command(ct => WriteAsync(interaction.SaveLocalAsync, ct), () => initialized && interaction.IsAvailable);
        OpenFaxCommand = Command(async ct => { if (await interaction.OpenFaxAsync(ct)) Status = "Тестовый факс открыт."; }, () => initialized && interaction.IsAvailable);
        SaveFaxCommand = Command(ct => WriteAsync(interaction.SaveFaxAsync, ct), () => initialized && interaction.IsAvailable && interaction.CanSaveFax);
        SaveRenditionCommand = Command(ct => WriteAsync(t => interaction.SelectedTarget is null
            ? interaction.SaveRenditionAsync(ExistingTargetResult!, false, t) : interaction.SaveSelectedRenditionAsync(false, t), ct),
            () => initialized && interaction.IsAvailable && (ExistingTargetResult is not null || interaction.SelectedTarget is not null));
        SavePrintedFormCommand = Command(ct => WriteAsync(t => interaction.SelectedTarget is null
            ? interaction.SaveRenditionAsync(ExistingTargetResult!, true, t) : interaction.SaveSelectedRenditionAsync(true, t), ct),
            () => initialized && interaction.IsAvailable && (ExistingTargetResult is not null || interaction.SelectedTarget is not null));
        OpenSavedCommand = Command(async ct =>
        {
            if (await interaction.OpenSavedAsync(LastSaveResult!, ct)) Status = "Сохранённое изображение открыто в редакторе.";
        }, () => initialized && interaction.IsAvailable && LastSaveResult?.IsComplete == true);
        SavePartCommand = Command(ct => WriteAsync(interaction.SavePartAsync, ct, subset: true),
            () => initialized && interaction.IsAvailable && interaction.CanSavePart);
        RemainderCommand = Command(ct => interaction.OpenRemainderAsync(ct),
            () => initialized && interaction.IsAvailable && interaction.CanOpenRemainder);
        RecoverCommand = Command(async ct =>
        {
            var captured = LastSaveResult ?? throw new InvalidOperationException("No actual save observation exists.");
            DocumentSaveResult? observed;
            try { observed = await interaction.RecoverAsync(captured, ct); }
            finally
            {
                if (interaction.SaveObservation is { } retained) ObserveRecovery(captured, retained);
            }
            ObserveRecovery(captured, observed);
        }, () => initialized && interaction.IsAvailable && LastSaveResult is not null);
        ReopenCommand = Command(async ct =>
        {
            if (await interaction.ReopenAsync(ct)) Status = "Стенд переоткрыт. Проверьте прежнее сохранение.";
            else Status = "Переоткрытие отменено. Черновики сохранены.";
        }, () => initialized && (LastSaveResult is not null || LastDeletionResult is not null));
        InitializeImageWorkflowCommands();
        interaction.Changed += InteractionChanged;
    }

    /// <summary>Проверяет точное монотонное восстановление, включая наблюдение, возвращённое только через неудачную очистку платформы.</summary>
    private void ObserveRecovery(DocumentSaveResult captured, DocumentSaveResult? observed)
    {
        if (observed is not null && (observed.OperationId != captured.OperationId || observed.Backend != captured.Backend ||
            observed.Required != captured.Required || captured.Identities is not null && observed.Identities != captured.Identities ||
            (observed.Completed & captured.Completed) != captured.Completed))
            throw new InvalidDataException("Recovery escaped original result.");
        Saved(observed);
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Краткое безопасное состояние без путей, исходных ошибок и данных документа.</summary>
    public string Status { get; private set; } = "Подготовка стенда…";
    /// <summary>Конечная процедура запуска, допускающая повтор до успешной инициализации.</summary>
    public AsyncUiCommand InitializeCommand { get; }
    /// <summary>Владеет проверкой сохранения нового документа и фактическим закрытием.</summary>
    public AsyncUiCommand SaveLocalCommand { get; }
    /// <summary>Владеет выбором образца или повторным использованием зарегистрированного редактора.</summary>
    public AsyncUiCommand OpenFaxCommand { get; }
    /// <summary>Владеет фиксацией текущего общего полученного материала и проверкой сохранения.</summary>
    public AsyncUiCommand SaveFaxCommand { get; }
    /// <summary>Добавляет представление через общий механизм допуска выполнения; неразрешённые дескрипторы нельзя вытеснить.</summary>
    public AsyncUiCommand SaveRenditionCommand { get; }
    /// <summary>Владеет первой вставкой печатной формы или явной заменой всех совпадений через тот же механизм допуска.</summary>
    public AsyncUiCommand SavePrintedFormCommand { get; }
    /// <summary>Открывает точный полный результат в общем редакторе стенда, не полагаясь на предполагаемый положительный идентификатор.</summary>
    public AsyncUiCommand OpenSavedCommand { get; }
    /// <summary>Владеет выбором страниц источника и первым сохранением подмножества до фактического закрытия окна.</summary>
    public AsyncUiCommand SavePartCommand { get; }
    /// <summary>Открывает или повторно открывает сохранённый остаток, не повторяя первое сохранение.</summary>
    public AsyncUiCommand RemainderCommand { get; }
    /// <summary>Одно зафиксированное фактическое наблюдение, сохраняемое при отмене окон и повторном открытии среды выполнения.</summary>
    public DocumentSaveResult? LastSaveResult { get; private set; }
    /// <summary>Последнее фактическое полное подтверждение цели; отменённая или отклонённая следующая проверка не стирает выбор цели.</summary>
    /// <remarks>Separate from LastSaveResult's mandatory uncertainty hold. Every action still requires a current exact probe.
    /// This is one presentation selection, not a second journal or an authority inferred from an integer ID.</remarks>
    public DocumentSaveResult? ExistingTargetResult { get; private set; }
    /// <summary>Отложенные скалярные подписи текущего списка зафиксированных представлений; байты источника здесь никогда не загружаются.</summary>
    public IReadOnlyList<string> CommittedImageCaptions => interaction.CommittedContent is { } current
        ? current.Images.Select(image => $"Изображение {image.ImageId}: {image.Pages} стр., {image.Format}" +
            (image.PrintedFormId is { } form ? $", печатная форма {form}" : "") +
            (current.MainImageId == image.ImageId ? " — основное" : "")).ToArray() : [];
    /// <summary>Открывает проверку исходного результата без нового запроса источника или сохранения.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Перезапуск принадлежащей модели среды выполнения сохраняет исходный дескриптор и закрытые доказательства.</summary>
    public AsyncUiCommand ReopenCommand { get; }

    /// <summary>Истина только для подтверждённого полного результата или доказанного отсутствия изменений; положительные идентификаторы и сама отмена не снимают обязанность восстановления.</summary>
    /// <remarks>Shared by the portable root and stand adapter's direct-call admission. Does not probe or mutate a journal.
    /// A subset companion has its own explicit resolution requirement in addition to this originating result.</remarks>
    public static bool IsResolvedObservation(DocumentSaveResult? result) => result is null || !result.CleanupRequired && (result.IsComplete ||
        result is
        {
            Outcome: DocumentSaveOutcome.NotStarted or DocumentSaveOutcome.Rejected,
            Phase: DocumentSavePhase.Accepted or DocumentSavePhase.Aborted, Identities: null, Completed: DocumentSaveRequiredSteps.None
        });

    /// <summary>Запрещает вытеснение до вызова любой платформенной записи; все возвращённые и запоздавшие наблюдения сохраняются до распространения ошибок очистки.</summary>
    /// <remarks>Runs on the serialized presentation context. Recovery/reopen/close bypass this admission gate;
    /// no new owner, publication or retry is created while an originating result/companion needs resolution.</remarks>
    private async Task WriteAsync(Func<CancellationToken, Task<DocumentSaveResult?>> write, CancellationToken token, bool subset = false)
    {
        if (!IsResolvedObservation(LastSaveResult) || interaction.HasPendingRemainder || HasUnresolvedDeletion)
        {
            Status = "Новое сохранение недоступно. Проверьте предыдущее сохранение или удаление и завершите работу с остатком, если он есть.";
            return;
        }
        try { Saved(await write(token)); }
        finally
        {
            if ((interaction.SaveObservation ?? (subset ? interaction.SubsetResult : null)) is { } retained && !ReferenceEquals(retained, LastSaveResult)) Saved(retained);
        }
    }

    private AsyncUiCommand Command(Func<CancellationToken, Task> action, Func<bool> available) => new(async (_, token) =>
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request; Notify();
        try { await action(request.Token); }
        catch (DocumentSaveOperationException failure) when (failure.Issue == DocumentSaveIssue.CapabilityUnavailable)
        { Status = "Выбранное действие недоступно на этом стенде."; }
        catch (OperationCanceledException) { Status = "Действие отменено. Состояние сохранения не сброшено."; }
        catch (Exception failure) { Failure(failure); Status = "Действие не завершено. Проверьте состояние и повторите действие."; }
        finally { active = null; Notify(); }
    }, logger, _ => !closing && !closed && active is null && available());

    private void Saved(DocumentSaveResult? result)
    {
        if (result is null) { Status = LastSaveResult is null ? "Окно сохранения закрыто." : "Окно закрыто. Предыдущая попытка доступна для проверки."; return; }
        if (result.OperationId == Guid.Empty) throw new InvalidDataException("Actual operation identity is absent.");
        if (LastSaveResult is { } previous && previous.OperationId != result.OperationId && !IsResolvedObservation(previous))
            throw new InvalidDataException("An unresolved recovery handle cannot be displaced.");
        LastSaveResult = result;
        if (result.IsComplete) ExistingTargetResult = result;
        Status = result.CleanupRequired ? "Результат сохранения получен. Проверьте освобождение рабочих файлов." :
            result.IsComplete ? "Документ сохранён; обязательные действия завершены." :
            result.Outcome == DocumentSaveOutcome.OutcomeUnknown ? "Результат сохранения не подтверждён. Проверьте сохранение…" :
            result.Outcome == DocumentSaveOutcome.Committed ? "Сохранение завершено частично. Проверьте оставшиеся действия…" :
            "Сохранение не выполнено. Можно проверить состояние попытки.";
    }
    private void InteractionChanged(object? sender, EventArgs args) => Notify();
    private void Notify()
    {
        ObserveNotification(() => PropertyChanged?.Invoke(this, new(null)));
        NotifyImageWorkflowCommands();
        foreach (var command in new[] { InitializeCommand, SaveLocalCommand, OpenFaxCommand, SaveFaxCommand, SaveRenditionCommand, SavePrintedFormCommand, OpenSavedCommand, SavePartCommand, RemainderCommand, RecoverCommand, ReopenCommand })
            if (command is not null) ObserveNotification(command.NotifyCanExecuteChanged);
    }
    /// <summary>Ошибки обратных вызовов представления не могут навсегда оставить допуск занятым или обойти наблюдение закрытия корневым владельцем.</summary>
    private void ObserveNotification(Action notify) { try { notify(); } catch (Exception error) { Failure(error); } }
    private void Failure(Exception error) { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Standalone desktop action failed with {ExceptionType}", error.GetType().Name); } catch { } }

    /// <summary>Совместно использует одно наблюдение закрытия; отказ или ошибка позволяют следующую явную попытку.</summary>
    public Task<bool> PrepareCloseAsync()
    {
        if (closed) return Task.FromResult(true);
        if (shutdown is { IsCompleted: true }) shutdown = null;
        if (shutdown is not null) return shutdown;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        try { closing = true; ObserveNotification(() => active?.Cancel()); Notify(); _ = CloseCoreAsync(completion); }
        catch (Exception failure) { closing = false; Failure(failure); completion.TrySetException(failure); }
        return shutdown;
    }
    /// <summary>Объединяет команды и проверяет черновики до принятого освобождения платформы; каждая ошибка завершает соответствующее ожидание.</summary>
    private async Task CloseCoreAsync(TaskCompletionSource<bool> completion)
    {
        bool allowed = false;
        try
        {
            await Task.WhenAll(InitializeCommand.ExecutionTask, SaveLocalCommand.ExecutionTask, OpenFaxCommand.ExecutionTask, SaveFaxCommand.ExecutionTask,
                SaveRenditionCommand.ExecutionTask, SavePrintedFormCommand.ExecutionTask, OpenSavedCommand.ExecutionTask, SavePartCommand.ExecutionTask, RemainderCommand.ExecutionTask, RecoverCommand.ExecutionTask, ReopenCommand.ExecutionTask);
            await JoinImageWorkflowCommandsAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var decision = await interaction.PrepareShutdownAsync(deadline.Token);
            if (!decision.Allowed) { Status = decision.Error.Length == 0 ? "Закрытие отменено. Черновик сохранён." : decision.Error; return; }
            await interaction.DisposeAsync(); interaction.Changed -= InteractionChanged;
            await InitializeCommand.DisposeAsync(); await SaveLocalCommand.DisposeAsync(); await OpenFaxCommand.DisposeAsync(); await SaveFaxCommand.DisposeAsync();
            await RecoverCommand.DisposeAsync(); await ReopenCommand.DisposeAsync();
            await SaveRenditionCommand.DisposeAsync(); await SavePrintedFormCommand.DisposeAsync();
            await OpenSavedCommand.DisposeAsync(); await SavePartCommand.DisposeAsync(); await RemainderCommand.DisposeAsync();
            await DisposeImageWorkflowCommandsAsync();
            closed = true; allowed = true;
        }
        catch (Exception failure) { Failure(failure); Status = "Стенд не закрыт. Разрешите незавершённые действия и повторите закрытие."; }
        finally
        {
            if (!closed) closing = false;
            try { Notify(); }
            catch (Exception failure) { Failure(failure); }
            finally { completion.TrySetResult(allowed); }
        }
    }
    /// <summary>Наблюдаемое освобождение отказывает при неразрешённых черновиках, не превращая закрытие в отбрасывание.</summary>
    public async ValueTask DisposeAsync()
    { if (!await PrepareCloseAsync()) throw new InvalidOperationException("Standalone close was refused."); }
}
