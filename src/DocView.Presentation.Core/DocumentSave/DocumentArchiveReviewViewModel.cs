using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Distinct captured reviews; electronic data deletion is not printed-image deletion.</summary>
public enum DocumentArchiveReviewKind
{
    /// <summary>Detached survivor/description and known inventory review for two documents.</summary>
    Merge,
    /// <summary>Confirmation of the whole captured document, never just an image.</summary>
    DocumentDelete,
    /// <summary>Confirmation of electronic data deletion, distinct from a printed image.</summary>
    ElectronicFormDelete
}

/// <summary>Review/native terminal observations; server confirmation is scoped to the original boundary.</summary>
public enum DocumentArchiveReviewOutcome
{
    /// <summary>No accepted choice after No/X/cancellation.</summary>
    Cancelled,
    /// <summary>Complete current facts differ from the captured baseline.</summary>
    Conflict,
    /// <summary>Captured target lacks the immediate required write permission.</summary>
    Denied,
    /// <summary>Review cannot execute through a proven original server contract.</summary>
    CapabilityUnavailable,
    /// <summary>The original native server boundary replied normally and its observed postconditions were retained.</summary>
    ServerConfirmed,
    /// <summary>Some original effects may have committed; only exact historical recovery is allowed.</summary>
    OutcomeUnknown
}

/// <summary>Explicit, finite confirmation adapter without archive writes or guessed server permission.</summary>
public interface IDocumentArchiveReviewInteraction : IDocumentMergeChoiceInteraction
{
    /// <summary>Confirms exactly this captured document or electronic data target; No/X returns false.</summary>
    Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token);
}

/// <summary>Portable connected archive review using existing merge rules and fresh complete metadata.</summary>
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

    /// <summary>Captures one target, or distinct same-authority merge targets, without IO or mutation.</summary>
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
    /// <summary>Restores exact actor-bound historical targets after restart; Confirm stays disabled even when current source vanished.</summary>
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
    /// <summary>The distinct captured action being reviewed.</summary>
    public DocumentArchiveReviewKind Kind { get; }
    /// <summary>Known immutable metadata, never a full server transfer inventory.</summary>
    public DocumentMergeFacts First { get; }
    /// <summary>Second immutable merge target; null for deletion.</summary>
    public DocumentMergeFacts? Second { get; }
    /// <summary>Existing source-shaped survivor/description/conflict state, without execution.</summary>
    public DocumentMergeSelectionViewModel? MergeChoice { get; }
    /// <summary>Terminal review observation, separate from save/deletion receipts.</summary>
    public DocumentArchiveReviewOutcome? Outcome { get; private set; }
    /// <summary>Safe visible review state. Unknown inventory is never represented as an empty collection.</summary>
    public string Status { get; private set; } = "Проверьте выбранные документы. Выполнение недоступно в текущем подключении.";
    /// <summary>Owns current-facts reads and explicit confirmation; never dispatches a mutation.</summary>
    public AsyncUiCommand ConfirmCommand { get; }
    /// <summary>Reads only the captured mutation's durable historical receipt, without repeating server calls.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Scoped actual native observation; null for review-only/undispatched paths.</summary>
    public NativeArchiveMutationResult? NativeResult { get; private set; }
    /// <summary>Configured original native boundary; no server-transfer inventory simulation is implied.</summary>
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

    /// <summary>Fresh read of each complete captured target with independent finite deadlines.</summary>
    private async Task<bool> CurrentAsync(CancellationToken token)
    {
        foreach (var captured in Second is null ? new[] { First } : new[] { First, Second })
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); // SQL uses the executor timeout.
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

    /// <summary>Shares one cancellation/join observation; cancelled review creates no operation or receipt.</summary>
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
