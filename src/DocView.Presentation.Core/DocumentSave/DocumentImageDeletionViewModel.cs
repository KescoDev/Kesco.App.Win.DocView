using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Собственное явное подтверждение удаления изображения; отказ, отмена и закрытие возвращают false без изменения метаданных и файлов.</summary>
/// <remarks>Platform view closes the actual prompt before returning and honors caller cancellation/deadline.
/// The request is private UI content, never diagnostic data or provider authority.</remarks>
public interface IDocumentImageDeletionInteraction
{
    /// <summary>Подтверждает только зафиксированную цель документа и изображения; смена выделения не перенаправляет запрос.</summary>
    Task<bool> ConfirmAsync(DocumentImageDeletionRequest request, CancellationToken token);
}

/// <summary>Независимое однократное удаление изображения и точное историческое восстановление без зависимостей от WPF, файлов и SQL.</summary>
/// <remarks>Caller captures current full facts before constructing the model. Initial rules are immediate
/// review; each command rereads current facts and the provider rechecks at mutation. One confirmation,
/// one submitted request; every unconfirmed submitted outcome permits recovery only. A deletion receipt
/// is historical metadata evidence, never physical cleanup, undo, a current UI baseline or a save checkpoint.
/// Close cancels/joins both owned commands and actual prompt closure without disposing the shared service.</remarks>
public sealed class DocumentImageDeletionViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentImageDeletionService service;
    private readonly IDocumentImageDeletionInteraction interaction;
    private readonly ILogger logger;
    private readonly DocumentArchiveMutationIssue initialIssue;
    private CancellationTokenSource? active;
    private Task? shutdown;
    private bool submitted, closing;

    /// <summary>Фиксирует неизменяемую точную цель; создание не выполняет ввод-вывод или операции поставщика.</summary>
    public DocumentImageDeletionViewModel(DocumentImageDeletionService service, DocumentImageDeletionRequest request,
        IDocumentImageDeletionInteraction interaction, ILogger<DocumentImageDeletionViewModel> logger, DocumentImageDeletionResult? previous = null)
    {
        this.service = service ?? throw new ArgumentNullException(nameof(service)); Request = request ?? throw new ArgumentNullException(nameof(request));
        request.Validate(); this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        if ((service.Backend == DocumentSaveBackend.SimulatorArchive) != (request.Original.Origin is SimulatorDocumentContext))
            throw new ArgumentException("Mixed image-deletion view origin.");
        initialIssue = DocumentMergeRules.ReviewImageDeletion(request.Original, request.ImageId);
        Status = !service.CanDeleteImages ? "Удаление изображений сейчас недоступно." : Describe(initialIssue);
        DeleteCommand = new((_, ct) => DeleteAsync(ct), logger, _ => CanDelete);
        RecoverCommand = new((_, ct) => RecoverAsync(ct), logger, _ => !closing && submitted &&
            State is DocumentSaveDialogState.ReconciliationRequired or DocumentSaveDialogState.Completed && !IsBusy);
        DeleteCommand.PropertyChanged += CommandChanged; RecoverCommand.PropertyChanged += CommandChanged;
        if (previous is not null)
        {
            if (previous.OperationId != request.OperationId || previous.Backend != service.Backend ||
                previous.Receipt is { } proof && (proof.ImageId != request.ImageId || !proof.Before.HasSameRevision(request.Original)))
                throw new ArgumentException("Previous deletion does not match original capture.");
            submitted = true; Apply(previous);
        }
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Точная неизменяемая цель и полная исходная версия, независимые от последующего выделения архива или окна.</summary>
    public DocumentImageDeletionRequest Request { get; }
    /// <summary>Состояние жизненного цикла; любой отправленный неподтверждённый результат допускает только восстановление.</summary>
    public DocumentSaveDialogState State { get; private set; } = DocumentSaveDialogState.Editing;
    /// <summary>Безопасное краткое состояние без ошибки поставщика, имени файла и частного содержимого документа.</summary>
    public string Status { get; private set; }
    /// <summary>Последнее точное наблюдение; удаление из метаданных подтверждает только соответствующее полное подтверждение.</summary>
    public DocumentImageDeletionResult? Result { get; private set; }
    /// <summary>Собственная команда ещё не завершилась, включая отмену и фактическое закрытие запроса пользователю.</summary>
    public bool IsBusy => DeleteCommand.IsRunning || RecoverCommand.IsRunning;
    /// <summary>Начальная проверка допускает явное действие, но не является текущим полномочием поставщика на изменение.</summary>
    public bool CanDelete => !closing && !submitted && State == DocumentSaveDialogState.Editing && !IsBusy &&
        service.CanDeleteImages && initialIssue == DocumentArchiveMutationIssue.None;
    /// <summary>Владеет новой проверкой, точным подтверждением и одной отправкой поставщику.</summary>
    public AsyncUiCommand DeleteCommand { get; }
    /// <summary>Читает только историческое подтверждение отправленной операции; не повторяет удаление и не создаёт новую операцию.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Запрашивает согласованную отмену; вызывающий или владелец всё равно ожидает завершения команды и запроса пользователю.</summary>
    public void CancelCurrent() => active?.Cancel();

    /// <summary>Фиксирует точную цель перед взаимодействием; изменившиеся сведения требуют закрытия и новой фиксации.</summary>
    private async Task DeleteAsync(CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        try
        {
            Set(DocumentSaveDialogState.Reviewing, "Проверка выбранного изображения…");
            var facts = await service.ReadAsync(Request.Original.Origin, Request.Original.Properties.DocumentId, request.Token);
            if (facts is null || !Request.Original.HasSameRevision(facts))
            { Set(DocumentSaveDialogState.Editing, "Документ изменился или недоступен. Обновите данные перед удалением."); return; }
            Set(DocumentSaveDialogState.Confirming, "Подтвердите удаление выбранного изображения.");
            if (!await interaction.ConfirmAsync(Request, request.Token))
            { Set(DocumentSaveDialogState.Editing, "Удаление отменено."); return; }
            request.Token.ThrowIfCancellationRequested();
            submitted = true; Set(DocumentSaveDialogState.Saving, "Удаление изображения…");
            Apply(await service.DeleteAsync(Request, request.Token));
        }
        catch (OperationCanceledException) { Unconfirmed(DocumentSaveIssue.Cancelled, "Удаление отменено."); }
        catch (Exception error)
        { Failure(error); Unconfirmed(DocumentSaveIssue.DependencyFailed, "Не удалось проверить удаление изображения."); }
        finally { active = null; Changed(); }
    }

    /// <summary>Читает только точное историческое доказательство; отсутствие записи сохраняет закреплённые исходные цель и операцию.</summary>
    private async Task RecoverAsync(CancellationToken token)
    {
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        Set(DocumentSaveDialogState.Recovering, "Проверка исхода удаления…");
        try { Apply(await service.RecoverAsync(Request.Original.Origin, Request.OperationId, Request.Original.Properties.DocumentId, Request.ImageId, request.Token)); }
        catch (OperationCanceledException) { Unconfirmed(DocumentSaveIssue.Cancelled, "Проверка исхода отменена."); }
        catch (Exception error) { Failure(error); Unconfirmed(DocumentSaveIssue.DependencyFailed, "Не удалось проверить исход удаления."); }
        finally { active = null; Changed(); }
    }
    /// <summary>Публикует только соответствующее полное историческое подтверждение; все другие отправленные результаты сохраняют режим восстановления.</summary>
    private void Apply(DocumentImageDeletionResult result)
    {
        bool invalidProof = false;
        try { result.Receipt?.Validate(); }
        catch (ArgumentException) { invalidProof = true; }
        if (invalidProof || !Enum.IsDefined(result.Outcome) || !Enum.IsDefined(result.Issue) ||
            result.Outcome != DocumentImageDeletionOutcome.Completed && result.Issue == DocumentSaveIssue.None ||
            result.Outcome == DocumentImageDeletionOutcome.Completed && !result.IsComplete ||
            result.Outcome != DocumentImageDeletionOutcome.Completed && result.Receipt is not null ||
            result.OperationId != Request.OperationId || result.Backend != service.Backend ||
            result.Receipt is { } proof && (proof.ImageId != Request.ImageId || !proof.Before.HasSameRevision(Request.Original)))
            result = new(Request.OperationId, service.Backend, DocumentImageDeletionOutcome.OutcomeUnknown, DocumentSaveIssue.InvalidReceipt);
        // Последующее неудачное или отменённое историческое наблюдение не может отозвать уже сохранённое точное доказательство.
        if (Result is { IsComplete: true } previous)
        {
            if (!result.IsComplete || previous.Receipt!.DeletedAt != result.Receipt!.DeletedAt ||
                !previous.Receipt.After.HasSameRevision(result.Receipt.After)) result = previous;
        }
        if (Result is { Outcome: DocumentImageDeletionOutcome.Rejected } refused && result.Outcome == DocumentImageDeletionOutcome.OutcomeUnknown)
            result = refused;
        Result = result;
        Set(result.IsComplete ? DocumentSaveDialogState.Completed : DocumentSaveDialogState.ReconciliationRequired,
            result.IsComplete ? "Изображение удалено из документа." : result.Outcome == DocumentImageDeletionOutcome.Rejected ?
                "Удаление отклонено до выполнения. Для нового действия обновите данные." : result.Issue == DocumentSaveIssue.Busy ?
                "Изображение занято. Завершите редактор и обновите данные перед новым действием." :
                "Удаление не подтверждено. Проверьте исход операции; повтор отключён.");
    }
    private void Unconfirmed(DocumentSaveIssue issue, string status)
    {
        if (submitted) Apply(new(Request.OperationId, service.Backend, DocumentImageDeletionOutcome.OutcomeUnknown, issue));
        else Set(DocumentSaveDialogState.Editing, status);
    }
    private static string Describe(DocumentArchiveMutationIssue issue) => issue switch
    {
        DocumentArchiveMutationIssue.MainImage => "Основное изображение удалить нельзя.",
        DocumentArchiveMutationIssue.ImageSigned => "Подписанное изображение удалить нельзя.",
        DocumentArchiveMutationIssue.LastContent => "Последнее содержимое документа удалить нельзя.",
        DocumentArchiveMutationIssue.None => "Проверьте выбранное изображение перед удалением.",
        _ => "Удаление выбранного изображения недоступно."
    };
    private void Failure(Exception error)
    { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Image deletion view operation failed with {ExceptionType}", error.GetType().Name); } catch { } }
    private void Set(DocumentSaveDialogState state, string status) { State = state; Status = status; Changed(); }
    private void Changed()
    { DeleteCommand.NotifyCanExecuteChanged(); RecoverCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();

    /// <summary>Публикует одно наблюдение завершения с поддержкой повторного входа, отменяет и ожидает команды; общая служба, подтверждения и файлы остаются у других владельцев.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainObservedAsync(completion); return new(shutdown);
    }
    /// <summary>Наблюдает фактическое завершение запроса пользователю и команды поставщика до отписки и публикации Closed.</summary>
    private async Task DrainObservedAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true; active?.Cancel(); await DeleteCommand.DisposeAsync(); await RecoverCommand.DisposeAsync();
            DeleteCommand.PropertyChanged -= CommandChanged; RecoverCommand.PropertyChanged -= CommandChanged;
            Set(DocumentSaveDialogState.Closed, "Окно удаления закрыто."); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
