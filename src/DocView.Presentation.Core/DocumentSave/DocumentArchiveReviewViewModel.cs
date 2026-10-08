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

/// <summary>Review-only terminal observations. No value means that an archive mutation occurred.</summary>
public enum DocumentArchiveReviewOutcome
{
    /// <summary>No accepted choice after No/X/cancellation.</summary>
    Cancelled,
    /// <summary>Complete current facts differ from the captured baseline.</summary>
    Conflict,
    /// <summary>Captured target lacks the immediate required write permission.</summary>
    Denied,
    /// <summary>Review cannot execute through a proven original server contract.</summary>
    CapabilityUnavailable
}

/// <summary>Explicit, finite confirmation adapter without archive writes or guessed server permission.</summary>
public interface IDocumentArchiveReviewInteraction : IDocumentMergeChoiceInteraction
{
    /// <summary>Confirms exactly this captured document or electronic data target; No/X returns false.</summary>
    Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token);
}

/// <summary>Portable connected archive review using existing merge rules and fresh complete metadata.</summary>
/// <remarks>Owns no mutation port. The unavailable master transfer inventory/body and electronic-data
/// trigger cannot be replaced by metadata-only simulation. After explicit confirmation, both original
/// captures are independently reread, then capability is refused without property/file writes. Closing
/// cancels and joins confirmation/read tasks; input and the selected stand target remain unchanged.</remarks>
public sealed class DocumentArchiveReviewViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IDocumentSaveTargetCatalog catalog;
    private readonly IDocumentArchiveReviewInteraction interaction;
    private readonly ILogger logger;
    private readonly CancellationTokenSource lifetime = new();
    private bool closing;
    private Task? shutdown;

    /// <summary>Captures one target, or distinct same-authority merge targets, without IO or mutation.</summary>
    public DocumentArchiveReviewViewModel(DocumentArchiveReviewKind kind, DocumentMergeFacts first,
        DocumentMergeFacts? second, IDocumentSaveTargetCatalog catalog, IDocumentArchiveReviewInteraction interaction, ILoggerFactory logging)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        ArgumentNullException.ThrowIfNull(first); first.Validate();
        if ((kind == DocumentArchiveReviewKind.Merge) != (second is not null)) throw new ArgumentException("Unexpected second review target.");
        Kind = kind; First = first; Second = second;
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        ArgumentNullException.ThrowIfNull(logging); logger = logging.CreateLogger<DocumentArchiveReviewViewModel>();
        if (second is not null)
        {
            MergeChoice = new(first, second, interaction, logging.CreateLogger<DocumentMergeSelectionViewModel>());
            MergeChoice.PropertyChanged += ChoiceChanged;
        }
        ConfirmCommand = new((_, token) => ConfirmAsync(token), logger, _ => !closing && Outcome is null &&
            (MergeChoice is null || MergeChoice.Candidate.Issue == DocumentArchiveMutationIssue.None));
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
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

    private async Task ConfirmAsync(CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        request.CancelAfter(TimeSpan.FromMinutes(3));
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
            Finish(DocumentArchiveReviewOutcome.CapabilityUnavailable);
        }
        catch (OperationCanceledException) { Finish(DocumentArchiveReviewOutcome.Cancelled); }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Archive review failed with {ExceptionType}", error.GetType().Name); } catch { }
            Finish(DocumentArchiveReviewOutcome.CapabilityUnavailable);
        }
    }

    /// <summary>Fresh read of each complete captured target with independent finite deadlines.</summary>
    private async Task<bool> CurrentAsync(CancellationToken token)
    {
        foreach (var captured in Second is null ? new[] { First } : new[] { First, Second })
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(10));
            var current = await catalog.ReadTargetAsync(captured.Origin, captured.Properties.DocumentId, deadline.Token);
            if (current is null || !captured.HasSameRevision(current)) return false;
        }
        return true;
    }
    private void Finish(DocumentArchiveReviewOutcome outcome)
    {
        Outcome = outcome;
        Status = outcome switch
        {
            DocumentArchiveReviewOutcome.Cancelled => "Действие отменено. Документы не изменены.",
            DocumentArchiveReviewOutcome.Conflict => "Выбранные данные или права изменились. Обновите выбор.",
            DocumentArchiveReviewOutcome.Denied => "Нет прав для выбранного действия.",
            _ => "Действие не выполнено: оно недоступно в текущем подключении. Документы не изменены."
        };
        ChoiceChanged(this, new(null));
    }
    private void ChoiceChanged(object? sender, PropertyChangedEventArgs args)
    { ConfirmCommand?.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }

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
            closing = true; await lifetime.CancelAsync(); await ConfirmCommand.DisposeAsync();
            if (MergeChoice is not null) { MergeChoice.PropertyChanged -= ChoiceChanged; await MergeChoice.DisposeAsync(); }
            if (Outcome is null) Finish(DocumentArchiveReviewOutcome.Cancelled);
            lifetime.Dispose(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
