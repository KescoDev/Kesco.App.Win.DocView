using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Различные зафиксированные проверки; удаление электронных данных отличается от удаления печатного изображения.</summary>
public enum DocumentArchiveReviewKind
{
    /// <summary>Отдельная проверка сохраняемого документа, описания и известного состава двух документов.</summary>
    Merge,
    /// <summary>Подтверждение всего зафиксированного документа, а не одного изображения.</summary>
    DocumentDelete,
    /// <summary>Подтверждение удаления электронных данных, отдельное от печатного изображения.</summary>
    ElectronicFormDelete
}

/// <summary>Конечные наблюдения проверки и собственного механизма; серверное подтверждение ограничено исходной границей.</summary>
public enum DocumentArchiveReviewOutcome
{
    /// <summary>После отказа, закрытия крестиком или отмены принятого выбора нет.</summary>
    Cancelled,
    /// <summary>Полные текущие сведения отличаются от зафиксированного исходного состояния.</summary>
    Conflict,
    /// <summary>Зафиксированная цель не имеет немедленно необходимого разрешения записи.</summary>
    Denied,
    /// <summary>Проверка не может выполняться через доказанный исходный серверный контракт.</summary>
    CapabilityUnavailable,
    /// <summary>Исходная граница собственного сервера ответила штатно, и наблюдаемые постусловия сохранены.</summary>
    ServerConfirmed,
    /// <summary>Часть исходных изменений могла зафиксироваться; разрешено только точное историческое восстановление.</summary>
    OutcomeUnknown
}

/// <summary>Явный конечный адаптер подтверждения без записей в архив и предполагаемых серверных разрешений.</summary>
public interface IDocumentArchiveReviewInteraction : IDocumentMergeChoiceInteraction
{
    /// <summary>Подтверждает именно этот зафиксированный документ или цель электронных данных; отказ и крестик возвращают false.</summary>
    Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token);
}

/// <summary>Переносимая проверка архива с подключением, использующая существующие правила объединения и свежие полные метаданные.</summary>
/// <remarks>An explicitly composed native boundary executes original SQL after full fresh admission;
/// review-only composition retains its capability refusal. Server-confirmed and uncertain effects are
/// distinct; recovery reads the retained receipt without repeating writes. Closing joins owned tasks.</remarks>
public sealed class DocumentArchiveReviewViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IDocumentSaveTargetCatalog? catalog;
    private readonly INativeArchiveMutationWorkflow? native;
    private NativeArchiveMutationRequest? submitted;
    private readonly IDocumentArchiveReviewInteraction interaction;
    private readonly ILogger logger;
    private readonly CancellationTokenSource lifetime = new();
    private bool closing;
    private Task? shutdown;

    /// <summary>Фиксирует одну цель или различные цели объединения с одинаковыми полномочиями без ввода-вывода и изменений.</summary>
    public DocumentArchiveReviewViewModel(DocumentArchiveReviewKind kind, DocumentMergeFacts first,
        DocumentMergeFacts? second, IDocumentSaveTargetCatalog? catalog, IDocumentArchiveReviewInteraction interaction, ILoggerFactory logging,
        INativeArchiveMutationWorkflow? native = null)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        ArgumentNullException.ThrowIfNull(first); first.Validate();
        if ((kind == DocumentArchiveReviewKind.Merge) != (second is not null)) throw new ArgumentException("Unexpected second review target.");
        Kind = kind; First = first; Second = second;
        if (catalog is null && native is null) throw new ArgumentNullException(nameof(catalog));
        if (native is not null && first.Origin is SimulatorDocumentContext) throw new ArgumentException("Native mutation cannot accept a simulator.");
        this.catalog = catalog; this.native = native;
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        ArgumentNullException.ThrowIfNull(logging); logger = logging.CreateLogger<DocumentArchiveReviewViewModel>();
        if (second is not null)
        {
            MergeChoice = new(first, second, interaction, logging.CreateLogger<DocumentMergeSelectionViewModel>());
            MergeChoice.PropertyChanged += ChoiceChanged;
        }
        ConfirmCommand = new((_, token) => ConfirmAsync(token), logger, _ => !closing && Outcome is null &&
            (MergeChoice is null || MergeChoice.Candidate.Issue == DocumentArchiveMutationIssue.None));
        RecoverCommand = new((_, token) => RecoverAsync(token), logger, _ => !closing && native is not null && submitted is not null &&
            !ConfirmCommand.IsRunning && Outcome is DocumentArchiveReviewOutcome.OutcomeUnknown or DocumentArchiveReviewOutcome.ServerConfirmed);
        ConfirmCommand.PropertyChanged += ChoiceChanged; RecoverCommand.PropertyChanged += ChoiceChanged;
        if (native is not null) Status = "Проверьте выбранные документы. Исходные серверные процедуры повторяться не будут.";
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Восстанавливает точные исторические цели, связанные с исполнителем, после перезапуска; Confirm остаётся запрещённым даже при исчезновении текущего источника.</summary>
    public void RestoreNativeOperation(NativeArchiveMutationRequest request, NativeArchiveMutationResult previous)
    {
        request.Validate();
        if (native is null || submitted is not null || Outcome is not null || ConfirmCommand.IsRunning || RecoverCommand.IsRunning ||
            !First.HasSameRevision(request.First) || (Second is null) != (request.Second is null) || Second is { } second && !second.HasSameRevision(request.Second!) ||
            request.Kind != (Kind == DocumentArchiveReviewKind.Merge ? NativeArchiveMutationKind.Merge : Kind == DocumentArchiveReviewKind.DocumentDelete ?
                NativeArchiveMutationKind.DocumentDelete : NativeArchiveMutationKind.ElectronicFormDelete) || previous.OperationId != request.OperationId)
            throw new ArgumentException("Historical native mutation does not match this view.");
        if (MergeChoice is not null) MergeChoice.RestoreHistoricalSelection(request.Merge!);
        submitted = request; Apply(previous);
    }
    /// <summary>Конкретное зафиксированное проверяемое действие.</summary>
    public DocumentArchiveReviewKind Kind { get; }
    /// <summary>Известные неизменяемые метаданные, а не полный серверный состав передачи.</summary>
    public DocumentMergeFacts First { get; }
    /// <summary>Вторая неизменяемая цель объединения; null для удаления.</summary>
    public DocumentMergeFacts? Second { get; }
    /// <summary>Существующее состояние сохраняемого документа, описания и конфликтов по структуре источника без выполнения.</summary>
    public DocumentMergeSelectionViewModel? MergeChoice { get; }
    /// <summary>Конечное наблюдение проверки, отдельное от подтверждений сохранения и удаления.</summary>
    public DocumentArchiveReviewOutcome? Outcome { get; private set; }
    /// <summary>Безопасное видимое состояние проверки. Неизвестный состав никогда не представляется пустой коллекцией.</summary>
    public string Status { get; private set; } = "Проверьте выбранные документы. Выполнение недоступно в текущем подключении.";
    /// <summary>Владеет чтением текущих сведений и явным подтверждением; никогда не отправляет изменение.</summary>
    public AsyncUiCommand ConfirmCommand { get; }
    /// <summary>Читает только долговременное историческое подтверждение зафиксированного изменения без повторных серверных вызовов.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Ограниченное фактическое наблюдение собственного механизма; null для путей одной проверки или без отправки.</summary>
    public NativeArchiveMutationResult? NativeResult { get; private set; }
    /// <summary>Настроенная исходная граница собственного механизма; имитация серверного состава передачи не подразумевается.</summary>
    public bool HasNativeBoundary => native is not null;

    private async Task ConfirmAsync(CancellationToken token)
    {
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromMinutes(3));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, budget.Token);
        try
        {
            if (!await CurrentAsync(request.Token)) { Finish(DocumentArchiveReviewOutcome.Conflict); return; }
            if (First.Properties.AllowedFields != DocumentPropertyFields.All ||
                Second is not null && Second.Properties.AllowedFields != DocumentPropertyFields.All)
            { Finish(DocumentArchiveReviewOutcome.Denied); return; }
            if (Kind == DocumentArchiveReviewKind.ElectronicFormDelete && !First.Properties.HasElectronicData)
            { Finish(DocumentArchiveReviewOutcome.CapabilityUnavailable); return; }
            if (MergeChoice is not null)
            {
                request.Token.ThrowIfCancellationRequested();
                using var cancelChoice = request.Token.Register(MergeChoice.CancelCurrent);
                await MergeChoice.ApproveCommand.ExecuteAsync();
                if (MergeChoice.Selection is null) { Finish(DocumentArchiveReviewOutcome.Cancelled); return; }
            }
            else if (!await interaction.ConfirmDeletionAsync(Kind, First, request.Token))
            { Finish(DocumentArchiveReviewOutcome.Cancelled); return; }
            request.Token.ThrowIfCancellationRequested();
            if (!await CurrentAsync(request.Token)) { Finish(DocumentArchiveReviewOutcome.Conflict); return; }
            if (native is not null)
            {
                bool whole = Kind == DocumentArchiveReviewKind.ElectronicFormDelete && First.Images.All(image => image.IsPrinted);
                if (whole && !await interaction.ConfirmDeletionAsync(DocumentArchiveReviewKind.DocumentDelete, First, request.Token))
                { Finish(DocumentArchiveReviewOutcome.Cancelled); return; }
                request.Token.ThrowIfCancellationRequested();
                submitted = new(Guid.NewGuid(), Kind switch { DocumentArchiveReviewKind.Merge => NativeArchiveMutationKind.Merge,
                    DocumentArchiveReviewKind.DocumentDelete => NativeArchiveMutationKind.DocumentDelete, _ => NativeArchiveMutationKind.ElectronicFormDelete },
                    First, Second, MergeChoice?.Selection?.Plan, whole);
                Status = "Выполняется исходная серверная операция…"; ChoiceChanged(this, new(null));
                Apply(await native.ExecuteAsync(submitted, request.Token)); return;
            }
            Finish(DocumentArchiveReviewOutcome.CapabilityUnavailable);
        }
        catch (OperationCanceledException) { Finish(submitted is null ? DocumentArchiveReviewOutcome.Cancelled : DocumentArchiveReviewOutcome.OutcomeUnknown); }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Archive review failed with {ExceptionType}", error.GetType().Name); } catch { }
            Finish(submitted is null ? DocumentArchiveReviewOutcome.CapabilityUnavailable : DocumentArchiveReviewOutcome.OutcomeUnknown);
        }
    }

    /// <summary>Свежее чтение каждой полной зафиксированной цели с независимыми конечными сроками.</summary>
    private async Task<bool> CurrentAsync(CancellationToken token)
    {
        foreach (var captured in Second is null ? new[] { First } : new[] { First, Second })
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); // SQL использует срок ожидания исполнителя.
            var current = native is not null ? await native.ReadAsync(captured.Origin, captured.Properties.DocumentId, deadline.Token)
                : await catalog!.ReadTargetAsync(captured.Origin, captured.Properties.DocumentId, deadline.Token);
            if (current is null || !captured.HasSameRevision(current)) return false;
        }
        return true;
    }
    private async Task RecoverAsync(CancellationToken token)
    {
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, budget.Token);
        try { if (submitted is not null && native is not null && await native.RecoverAsync(submitted.OperationId, deadline.Token) is { } observation) Apply(observation); }
        catch (Exception error) { try { logger.LogWarning("Native mutation recovery {OperationId} failed with {ExceptionType}", submitted?.OperationId, error.GetType().Name); } catch { } }
    }
    private void Apply(NativeArchiveMutationResult result)
    {
        try
        {
            if (submitted is null || result.OperationId != submitted.OperationId || !Enum.IsDefined(result.Outcome) || !Enum.IsDefined(result.Issue) ||
                (result.Outcome == NativeArchiveMutationOutcome.ServerConfirmed) != (result.Receipt is not null)) throw new InvalidDataException("Invalid native mutation result.");
            if ((result.Outcome == NativeArchiveMutationOutcome.ServerConfirmed) != (result.Issue == DocumentSaveIssue.None)) throw new InvalidDataException("Contradictory native mutation result.");
            result.Receipt?.Validate();
            if (result.Receipt is { } proof && (!proof.Request.First.HasSameRevision(submitted.First) || proof.Request.Kind != submitted.Kind ||
                proof.Request.OperationId != submitted.OperationId || (proof.Request.Second is null) != (submitted.Second is null) ||
                proof.Request.Second is { } second && !second.HasSameRevision(submitted.Second!) || proof.Request.WholeDocumentConfirmed != submitted.WholeDocumentConfirmed ||
                proof.Request.Merge?.SurvivingDocumentId != submitted.Merge?.SurvivingDocumentId || proof.Request.Merge?.RemovedDocumentId != submitted.Merge?.RemovedDocumentId ||
                proof.Request.Merge?.Description != submitted.Merge?.Description)) throw new InvalidDataException("Retargeted native mutation receipt.");
            if (NativeResult?.Outcome == NativeArchiveMutationOutcome.ServerConfirmed && result.Outcome != NativeArchiveMutationOutcome.ServerConfirmed) return;
            NativeResult = result;
            Finish(result.Outcome == NativeArchiveMutationOutcome.ServerConfirmed ? DocumentArchiveReviewOutcome.ServerConfirmed :
                result.Outcome == NativeArchiveMutationOutcome.Unknown ? DocumentArchiveReviewOutcome.OutcomeUnknown :
                result.Issue == DocumentSaveIssue.Denied ? DocumentArchiveReviewOutcome.Denied : result.Issue == DocumentSaveIssue.Conflict ?
                DocumentArchiveReviewOutcome.Conflict : DocumentArchiveReviewOutcome.CapabilityUnavailable);
        }
        catch { if (NativeResult?.Outcome != NativeArchiveMutationOutcome.ServerConfirmed) Finish(DocumentArchiveReviewOutcome.OutcomeUnknown); }
    }
    private void Finish(DocumentArchiveReviewOutcome outcome)
    {
        Outcome = outcome;
        Status = outcome switch
        {
            DocumentArchiveReviewOutcome.Cancelled => "Действие отменено. Документы не изменены.",
            DocumentArchiveReviewOutcome.Conflict => "Выбранные данные или права изменились. Обновите выбор.",
            DocumentArchiveReviewOutcome.Denied => "Нет прав для выбранного действия.",
            DocumentArchiveReviewOutcome.ServerConfirmed => "Исходная серверная операция подтверждена. Обновите список документов.",
            DocumentArchiveReviewOutcome.OutcomeUnknown => "Исход операции не подтверждён; возможны частичные изменения. Повтор отключён. Проверьте исход по журналу.",
            _ => "Действие не выполнено: оно недоступно в текущем подключении. Документы не изменены."
        };
        ChoiceChanged(this, new(null));
    }
    private void ChoiceChanged(object? sender, PropertyChangedEventArgs args)
    { ConfirmCommand?.NotifyCanExecuteChanged(); RecoverCommand?.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }

    /// <summary>Совместно использует одно наблюдение отмены и ожидания завершения; отменённая проверка не создаёт операции или подтверждения.</summary>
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
            closing = true; await lifetime.CancelAsync(); await ConfirmCommand.DisposeAsync(); await RecoverCommand.DisposeAsync();
            ConfirmCommand.PropertyChanged -= ChoiceChanged; RecoverCommand.PropertyChanged -= ChoiceChanged;
            if (MergeChoice is not null) { MergeChoice.PropertyChanged -= ChoiceChanged; await MergeChoice.DisposeAsync(); }
            if (Outcome is null) Finish(DocumentArchiveReviewOutcome.Cancelled);
            lifetime.Dispose(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
