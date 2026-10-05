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

    /// <summary>Captures exact operation and borrowed services without initiating file/database IO.</summary>
    public DocumentSaveCompletionViewModel(Guid operationId, DocumentSaveCoordinator saves,
        IDocumentSaveCompletionInteraction interaction, ILogger<DocumentSaveCompletionViewModel> logger)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An exact saved operation is required.");
        OperationId = operationId; this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Status = saves.CanContinueCompletion ? "Проверьте незавершённые действия сохранения." :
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
    /// <summary>Requests cancellation while ownership remains with the awaited command.</summary>
    public void CancelCurrent() => active?.Cancel();

    private Task ReviewAsync(CancellationToken token) => RunAsync(DocumentSaveDialogState.Reviewing, "Проверка сохранённого документа…",
        async ct =>
        {
            Review = await saves.ReadCompletionAsync(OperationId, ct);
            Set(DocumentSaveDialogState.Editing, Review.Missing == DocumentSaveRequiredSteps.None ?
                "Обязательные действия завершены. Проверьте результат операции." : "Проверьте оставшиеся действия перед подтверждением.");
        }, token);

    /// <summary>Always refreshes before prompting; a changed state after approval is rejected by provider CAS.</summary>
    private Task ContinueAsync(CancellationToken token) => RunAsync(DocumentSaveDialogState.Reviewing, "Обновление данных перед завершением…",
        async ct =>
        {
            Review = await saves.ReadCompletionAsync(OperationId, ct); Changed();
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
        async ct => { Review = null; Apply(await saves.RecoverAsync(OperationId, ct)); }, token);

    /// <summary>Owns deadline/prompt/provider task and safe errors; no review data is sent to the logging engine.</summary>
    private async Task RunAsync(DocumentSaveDialogState state, string status, Func<CancellationToken, Task> action, CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = linked;
        Set(state, status);
        try { await action(linked.Token); }
        catch (OperationCanceledException)
        { Review = null; Set(DocumentSaveDialogState.ReconciliationRequired, "Действие отменено. Проверьте фактический результат."); }
        catch (Exception error)
        {
            try { logger.LogWarning("Save completion view failed: {OperationId}; {ExceptionType}", OperationId, error.GetType().Name); } catch { }
            Review = null; Set(DocumentSaveDialogState.ReconciliationRequired, "Не удалось завершить действие. Проверьте результат или обновите данные.");
        }
        finally { active = null; Changed(); }
    }

    private void Apply(DocumentSaveResult result)
    {
        if (result.OperationId != OperationId) throw new InvalidDataException("Completion escaped original operation.");
        Result = result; Review = null;
        Set(result.IsComplete ? DocumentSaveDialogState.Completed : DocumentSaveDialogState.ReconciliationRequired,
            result.IsComplete ? "Документ сохранён; обязательные действия завершены." :
                "Сохранение завершено частично или не подтверждено. Проверьте результат и оставшиеся действия.");
    }
    private void Set(DocumentSaveDialogState state, string status) { State = state; Status = status; Changed(); }
    private void Changed()
    {
        ReviewCommand.NotifyCanExecuteChanged(); ContinueCommand.NotifyCanExecuteChanged(); RecoverCommand.NotifyCanExecuteChanged();
        PropertyChanged?.Invoke(this, new(null));
    }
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
            closing = true; active?.Cancel(); await ReviewCommand.DisposeAsync(); await ContinueCommand.DisposeAsync(); await RecoverCommand.DisposeAsync();
            ReviewCommand.PropertyChanged -= CommandChanged; ContinueCommand.PropertyChanged -= CommandChanged; RecoverCommand.PropertyChanged -= CommandChanged;
            Set(DocumentSaveDialogState.Closed, "Окно проверки закрыто."); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
