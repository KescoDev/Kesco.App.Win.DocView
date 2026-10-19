using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Исходный выбор SaveChanges для остатка; Save остаётся значением по умолчанию даже при недоступной возможности.</summary>
public enum DocumentSaveRemainderChoice
{
    /// <summary>Явно заменить оригинал зафиксированными оставшимися страницами по отдельному проверенному протоколу.</summary>
    Save,
    /// <summary>Оставить оригинал неизменным и отбросить частный остаток, при необходимости предварительно открыв независимую копию.</summary>
    DontSave
}

/// <summary>Передача платформе для независимого окна копии; не подразумевает прав на файл, базу данных или редактирование.</summary>
/// <remarks>Until true is returned, the caller owns the copy. False/error/cancellation must close and join any
/// created window first; true transfers ownership to the host after an actual ready window acknowledgment.
/// A late cancellation cannot turn an already completed transfer into false. The host closes the copy on its
/// own window close, and the root joins all copy windows before shutting down the shared renderer/provider.</remarks>
public interface IDocumentSaveRemainderCopyHost
{
    /// <summary>Открывает ограниченное по времени отменяемое взаимодействие платформы и сообщает о фактической передаче владения.</summary>
    Task<bool> OpenAsync(DocumentDetachedCopy copy, CancellationToken token);
}

/// <summary>Собственное явное подтверждение новой проверки исходного изображения и реквизитов перед вторым сохранением на стенде.</summary>
public interface IDocumentSaveRemainderReplacementInteraction
{
    /// <summary>Подтверждает именно этот снимок назначения и текущего источника; отмена или закрытие возвращают false после фактического закрытия запроса.</summary>
    Task<bool> ConfirmAsync(DocumentSaveRemainderReplacementReview review, CancellationToken token);
    /// <summary>Может ли этот узел размещения показать существующее завершение точного результата с новым явным одобрением.</summary>
    bool CanCompleteSecond => false;
    /// <summary>Владеет закреплёнными окнами второго восстановления и одобрения до фактического закрытия; повторно изображение не отправляет.</summary>
    Task CompleteSecondAsync(DocumentSaveResult original, CancellationToken token) => throw new NotSupportedException("Second completion view is unavailable.");
}

/// <summary>Независимое от среды решение владельца об остатке SavePart после завершения точного первого сохранения, без его повторения.</summary>
/// <remarks>Source default Save/Don't save/Open copy choices are preserved. Unproven native/local source
/// replacement is unavailable; a separately composed stand workflow never selects the reduced native RPC.
/// Discard/copy leave the source unchanged; second-save failure leaves the successful first save independent.
/// Cancellation or a partial copy handoff retains
/// remainder ownership; after copy transfer, retry performs only cleanup, never opens another copy.
/// One serialized presentation-context action, common logging and observed command/prompt close. Closing
/// this model does not discard the remainder or a copy already transferred to its independent host.</remarks>
public sealed class DocumentSaveRemainderViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentSaveRemainders remainders;
    private readonly IDocumentSaveRemainderCopyHost? host;
    private readonly ILogger logger;
    private readonly DocumentSaveRemainderReplacement? replacement;
    private readonly IDocumentSaveRemainderReplacementInteraction? replacementInteraction;
    private readonly bool firstAborted;
    private CancellationTokenSource? active;
    private DocumentDetachedCopy? pendingCopy;
    private Task? shutdown;
    private bool closing;

    /// <summary>Фиксирует идентификатор первой операции без ввода-вывода, передачи права удержания ресурса и автоматического действия по умолчанию.</summary>
    /// <remarks>An optional exact Aborted observation exposes only private discard, revalidated against the
    /// journal at execution. Completed first operations use the retained-owner proof instead. The platform
    /// host supplies finite original confirmation and optional second completion views; neither grants cleanup.</remarks>
    public DocumentSaveRemainderViewModel(Guid firstOperationId, DocumentSaveRemainders remainders,
        ILogger<DocumentSaveRemainderViewModel> logger, IDocumentSaveRemainderCopyHost? host = null,
        DocumentSaveRemainderReplacement? replacement = null, IDocumentSaveRemainderReplacementInteraction? replacementInteraction = null,
        DocumentSaveResult? firstObservation = null)
    {
        if (firstOperationId == Guid.Empty) throw new ArgumentException("Missing first-save identity.");
        FirstOperationId = firstOperationId; this.remainders = remainders ?? throw new ArgumentNullException(nameof(remainders));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); this.host = host;
        if ((replacement is null) != (replacementInteraction is null)) throw new ArgumentException("Incomplete second-save interaction composition.");
        this.replacement = replacement; this.replacementInteraction = replacementInteraction;
        if (firstObservation is not null && (firstObservation.OperationId != firstOperationId ||
            firstObservation.Phase != DocumentSavePhase.Aborted)) throw new ArgumentException("Only the exact aborted first observation is supported here.");
        firstAborted = firstObservation is not null;
        if (firstAborted) Choice = DocumentSaveRemainderChoice.DontSave;
        LoadCommand = new((_, ct) => LoadAsync(ct), logger, _ => !closing && !IsBusy && !Resolved);
        ApplyCommand = new((_, ct) => ApplyAsync(ct), logger, _ => CanApply);
        RecoverCommand = new((_, ct) => RecoverAsync(ct), logger, _ => !closing && !Resolved && !IsBusy && SecondSubmitted && !SecondKnownNoEffects && SecondResult?.IsComplete != true);
        CompleteSecondCommand = new((_, ct) => CompleteSecondAsync(ct), logger, _ => !closing && !Resolved && !IsBusy && SecondSubmitted &&
            !SecondKnownNoEffects && SecondResult is { IsComplete: false } && replacementInteraction?.CanCompleteSecond == true);
        LoadCommand.PropertyChanged += CommandChanged; ApplyCommand.PropertyChanged += CommandChanged; RecoverCommand.PropertyChanged += CommandChanged;
        CompleteSecondCommand.PropertyChanged += CommandChanged;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Точная операция выбранных страниц; заголовок окна не определяет новый документ или изображение.</summary>
    public Guid FirstOperationId { get; }
    /// <summary>Только подтверждённый дескриптор частного остатка; замена требует отдельной проверки текущего источника.</summary>
    public DocumentSaveRemainder? Remainder { get; private set; }
    /// <summary>Исходный выбор по умолчанию; открытие модели не выполняет его.</summary>
    public DocumentSaveRemainderChoice Choice { get; private set; } = DocumentSaveRemainderChoice.Save;
    /// <summary>Явный флажок «Не сохранять / Открыть копию»; не заменяет замену источника.</summary>
    public bool OpenCopy { get; private set; }
    /// <summary>Фактическая передача владения платформе; одного подготовленного дескриптора недостаточно для открытого окна.</summary>
    public bool CopyOpened { get; private set; }
    /// <summary>Истина только после завершённой очистки частного остатка без изменения первого сохранённого документа.</summary>
    public bool Resolved { get; private set; }
    /// <summary>Только возможность второго сохранения на стенде; флаг не разрешает непроверенную замену собственными средствами или локально.</summary>
    public bool CanSave => !firstAborted && replacement is not null;
    /// <summary>Фактический барьер второй отправки; закрепляет восстановление только для чтения вместо новой перезаписи источника.</summary>
    public bool SecondSubmitted { get; private set; }
    /// <summary>Наблюдаемый отдельный второй результат; его ошибка не переписывает успешный первый результат.</summary>
    public DocumentSaveResult? SecondResult { get; private set; }
    /// <summary>Явная независимая копия требует собственного средства подготовки и отрисовки, а также конкретного владельца окна.</summary>
    public bool CanOpenCopy => !firstAborted && remainders.CanOpenCopy && host is not null;
    /// <summary>Ввод изменяется только до фактической передачи копии и пока собственное действие бездействует.</summary>
    public bool CanChoose => !closing && !Resolved && !IsBusy && !CopyOpened &&
        (!SecondSubmitted || SecondKnownNoEffects);
    private bool SecondKnownNoEffects => SecondResult?.Phase == DocumentSavePhase.Aborted ||
        replacement?.HasConfirmedNoEffects(FirstOperationId) == true;
    /// <summary>Выполняются только доступные подтверждённые решения; очистка восстановления не повторяет передачу окна копии.</summary>
    public bool CanApply => !closing && !Resolved && !IsBusy && (Remainder is not null || firstAborted) &&
        (Choice == DocumentSaveRemainderChoice.Save ? CanSave && (!SecondSubmitted || SecondResult?.IsComplete == true) :
            (!SecondSubmitted || CanChoose) && (!OpenCopy || CanOpenCopy || CopyOpened));
    /// <summary>Владеет ли сейчас взаимодействием одна из двух наблюдаемых команд.</summary>
    public bool IsBusy => LoadCommand.IsRunning || ApplyCommand.IsRunning || RecoverCommand.IsRunning || CompleteSecondCommand.IsRunning;
    /// <summary>Краткое состояние без частных данных источника и необработанных ошибок зависимостей.</summary>
    public string Status { get; private set; } = "Проверка сохранения выбранных страниц.";
    /// <summary>Читает точные устойчивые свидетельства первого сохранения без повторения сохранения или изменения источника.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Управляет явным отказом от остатка, передачей независимой копии и наблюдаемой очисткой.</summary>
    public AsyncUiCommand ApplyCommand { get; }
    /// <summary>Сверяет только точную вторую операцию; не отправляет и не восстанавливает её заново.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Явно завершает недостающую группу закреплённой второй операции существующим способом, затем независимо проверяет канонический результат.</summary>
    public AsyncUiCommand CompleteSecondCommand { get; }

    /// <summary>Выбирает действие переключателя источника; непосредственная замена источника через этот метод установки не выполняется.</summary>
    public void Choose(DocumentSaveRemainderChoice value)
    { if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value)); if (!CanChoose) return; Choice = value; Changed(); }
    /// <summary>Меняет только выбор «Не сохранять / Открыть копию», пока доступна соответствующая конкретная возможность.</summary>
    public void ChooseOpenCopy(bool value)
    { if (!CanChoose || Choice != DocumentSaveRemainderChoice.DontSave || value && !CanOpenCopy) return; OpenCopy = value; Changed(); }
    /// <summary>Запрашивает согласованную отмену; владелец всё равно ожидает все незавершённые взаимодействия.</summary>
    public void CancelCurrent()
    { try { active?.Cancel(); } catch (Exception error) { Failure(error, "Отмена запрошена. Ожидание завершения действия."); } }

    private async Task LoadAsync(CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token); active = request;
        try
        {
            if (firstAborted)
            {
                Status = "Первое сохранение отменено до отправки. Можно удалить только временный остаток.";
                return;
            }
            Remainder = await remainders.ReadConfirmedAsync(FirstOperationId, request.Token);
            if (replacement is not null)
            { SecondSubmitted = replacement.HasSubmitted(FirstOperationId); SecondResult = replacement.LastObserved(FirstOperationId); }
            Status = CanSave ? "Выбранные страницы сохранены. Выберите действие для остатка." :
                Remainder.Backend == DocumentSaveBackend.NativeArchive ?
                "Выбранные страницы сохранены. Исходное изображение в архиве не изменено. Замена остатком недоступна: серверный контракт не защищает от конкурентного изменения. Можно открыть копию или явно удалить только временный остаток." :
                "Выбранные страницы сохранены. Сохранение остатка в источник пока недоступно.";
        }
        catch (OperationCanceledException) { Status = "Проверка отменена. Остаток сохранён для дальнейшей обработки."; }
        catch (Exception error) { Failure(error, "Не удалось подтвердить первое сохранение. Остаток удерживается."); }
        finally { active = null; Changed(); }
    }
    private async Task ApplyAsync(CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        try
        {
            if (Choice == DocumentSaveRemainderChoice.Save)
            {
                if (!SecondSubmitted)
                {
                    var review = await replacement!.ReviewAsync(FirstOperationId, request.Token);
                    if (!await replacementInteraction!.ConfirmAsync(review, request.Token))
                    { Status = "Сохранение остатка отменено. Первое сохранение завершено."; return; }
                    request.Token.ThrowIfCancellationRequested();
                    SecondResult = await replacement.SubmitAsync(review, request.Token);
                    SecondSubmitted = replacement.HasSubmitted(FirstOperationId);
                }
                await FinishSecondAsync(request.Token); return;
            }
            if (OpenCopy && !CopyOpened)
            {
                pendingCopy ??= await remainders.OpenIndependentCopyAsync(FirstOperationId, request.Token);
                if (!await host!.OpenAsync(pendingCopy, request.Token))
                {
                    await pendingCopy.DisposeAsync(); pendingCopy = null;
                    Status = "Копия не открыта. Остаток сохранён для дальнейшей обработки."; return;
                }
                pendingCopy = null; CopyOpened = true;
            }
            await remainders.DiscardAsync(FirstOperationId, request.Token);
            Resolved = true; Status = firstAborted ? "Временный остаток удалён. Исходный файл не изменён." :
                CopyOpened ? "Копия открыта. Исходный файл не заменён." : "Исходный файл не заменён.";
        }
        catch (OperationCanceledException)
        { Status = CopyOpened ? "Копия открыта. Обработку остатка нужно завершить." : "Действие отменено. Остаток удерживается."; }
        catch (Exception error)
        {
            Failure(error, error is DocumentSaveOperationException { Issue: DocumentSaveIssue.Busy } ?
            "Завершите исходный редактор и повторите проверку остатка." : CopyOpened ?
            "Копия открыта. Не удалось освободить остаток." : "Не удалось обработать остаток. Первое сохранение не отменено.");
        }
        finally { SyncSecondSubmitted(); active = null; Changed(); }
    }
    private async Task RecoverAsync(CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token); active = request;
        try { SecondResult = await replacement!.RecoverAsync(FirstOperationId, request.Token); await FinishSecondAsync(request.Token); }
        catch (OperationCanceledException) { Status = "Проверка второго сохранения отменена. Остаток удерживается."; }
        catch (Exception error) { Failure(error, "Второе сохранение не подтверждено. Остаток удерживается."); }
        finally { active = null; Changed(); }
    }
    private async Task FinishSecondAsync(CancellationToken token)
    {
        if (SecondResult?.IsComplete != true)
        { Status = "Второе сохранение не подтверждено. Первое завершено; остаток удерживается."; return; }
        await remainders.DiscardAsync(FirstOperationId, token); Resolved = true;
        Status = "Остаток сохранён в исходном варианте. Выбранные страницы сохранены отдельно.";
    }
    private async Task CompleteSecondAsync(CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        try
        {
            await replacementInteraction!.CompleteSecondAsync(SecondResult!, request.Token);
            // Одного подтверждения представления недостаточно: очистку может разрешить только исходная закреплённая фиксация Application.
            SecondResult = await replacement!.RecoverAsync(FirstOperationId, request.Token);
            await FinishSecondAsync(request.Token);
        }
        catch (OperationCanceledException) { Status = "Завершение второго сохранения отменено. Остаток удерживается."; }
        catch (Exception error) { Failure(error, "Второе сохранение не завершено. Остаток удерживается."); }
        finally { SyncSecondSubmitted(); active = null; Changed(); }
    }
    private void SyncSecondSubmitted()
    {
        if (Resolved || replacement is null) return;
        try { SecondSubmitted = replacement.HasSubmitted(FirstOperationId); }
        catch (Exception error) { Failure(error, "Не удалось проверить вторую операцию. Остаток удерживается."); }
    }
    private void Failure(Exception error, string status)
    { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Remainder decision {OperationId} failed with {ExceptionType}", FirstOperationId, error.GetType().Name); } catch { } Status = status; }
    private void Changed()
    { LoadCommand.NotifyCanExecuteChanged(); ApplyCommand.NotifyCanExecuteChanged(); RecoverCommand.NotifyCanExecuteChanged(); CompleteSecondCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();

    /// <summary>Отменяет команды и передачу окна, ожидает их завершения, затем закрывает лишь копию, ещё принадлежащую этому владельцу; свидетельства остатка сохраняются.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null && !shutdown.IsFaulted) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainObservedAsync(completion); return new(completion.Task);
    }
    private async Task DrainObservedAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true; CancelCurrent(); await Task.WhenAll(LoadCommand.DisposeAsync().AsTask(), ApplyCommand.DisposeAsync().AsTask(), RecoverCommand.DisposeAsync().AsTask(), CompleteSecondCommand.DisposeAsync().AsTask());
            if (pendingCopy is not null) { await pendingCopy.DisposeAsync(); pendingCopy = null; }
            LoadCommand.PropertyChanged -= CommandChanged; ApplyCommand.PropertyChanged -= CommandChanged; RecoverCommand.PropertyChanged -= CommandChanged;
            CompleteSecondCommand.PropertyChanged -= CommandChanged;
            Changed(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
