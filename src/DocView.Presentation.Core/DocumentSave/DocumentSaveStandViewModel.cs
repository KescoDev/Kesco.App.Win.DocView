using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Platform-owned standalone save/editor interactions, without runtime/provider or WPF types.</summary>
/// <remarks>Methods/events run on the caller's serialized presentation context. Implementation owns child
/// windows and dependency disposal; ViewModel owns every request. Results are actual save observations,
/// never guessed success from positive IDs. No simulator receipt grants native workflow permission.</remarks>
public interface IDocumentSaveStandInteraction : IAsyncDisposable
{
    /// <summary>Displayed acquisition can currently capture SaveAll.</summary>
    bool CanSaveFax { get; }
    /// <summary>Current archived editor can capture a proper subset and no prior remainder awaits disposition.</summary>
    bool CanSavePart => false;
    /// <summary>An exact completed subset receipt has an unresolved retained remainder.</summary>
    bool CanOpenRemainder => false;
    /// <summary>Actual subset observation retained even when window cleanup fails after submission.</summary>
    DocumentSaveResult? SubsetResult => null;
    /// <summary>Last actual originating local/fax/subset observation, captured before child cleanup; recovery preserves its exact identity.</summary>
    DocumentSaveResult? SaveObservation => null;
    /// <summary>A subset companion still needs explicit disposition, including unknown first/second results and failed cleanup.</summary>
    bool HasPendingRemainder => false;
    /// <summary>Readonly current content reloaded after an actual completed standalone save; never a success or permission grant.</summary>
    DocumentContentSnapshot? CommittedContent => null;
    /// <summary>Initialized composition remains available for new actions.</summary>
    bool IsAvailable { get; }
    /// <summary>Current availability changed on the owning presentation context.</summary>
    event EventHandler? Changed;
    /// <summary>Opens standalone dependencies without a native database executor.</summary>
    Task InitializeAsync(CancellationToken token);
    /// <summary>Owns new-document review until actual close and returns its observed result.</summary>
    Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token);
    /// <summary>Displays a registered shared fax; false means explicit picker cancel.</summary>
    Task<bool> OpenFaxAsync(CancellationToken token);
    /// <summary>Captures displayed acquisition and observes save review until actual close.</summary>
    Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token);
    /// <summary>Owns an existing-target rendition review authorized by the exact completed stand receipt.</summary>
    Task<DocumentSaveResult?> SaveRenditionAsync(DocumentSaveResult original, bool printedForm, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Owns rendition/printed review for a freshly chosen catalog target, without inventing an originating save receipt.</summary>
    Task<DocumentSaveResult?> SaveSelectedRenditionAsync(bool printedForm, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Opens only the exact image supplied by a complete originating standalone receipt.</summary>
    Task<bool> OpenSavedAsync(DocumentSaveResult original, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Owns stable-page selection and the existing save review, retaining the actual first result.</summary>
    Task<DocumentSaveResult?> SavePartAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Owns the exact first-operation remainder decision; closure alone does not discard it.</summary>
    Task OpenRemainderAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Observes exact-result recovery; null means no new coordinator observation, preserving the root's historical handle.</summary>
    Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token) => throw new NotSupportedException("Recovery view is unavailable.");
    /// <summary>Reopens the same captured runtime scope after draft review; never submits content or discovers operations.</summary>
    Task<bool> ReopenAsync(CancellationToken token) => throw new NotSupportedException("Runtime reopen is unavailable.");
    /// <summary>Resolves shared drafts before teardown; refusal preserves their owners/windows.</summary>
    Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token);
    /// <summary>Exact current target chosen through the bounded stand browser, separate from operation recovery.</summary>
    DocumentSaveTargetSelection? SelectedTarget => null;
    /// <summary>Live archived shared editor has a capture-capable current graph.</summary>
    bool CanSaveAll => false;
    /// <summary>Chosen current image is the exact live editor source for supported standalone replacement.</summary>
    bool CanReplaceImage => false;
    /// <summary>Last deletion observation retained before failed window cleanup.</summary>
    DocumentImageDeletionResult? DeletionObservation => null;
    /// <summary>Owns lazy target selection; Cancel leaves previous selection unchanged.</summary>
    Task<bool> ChooseTargetAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Opens the selected exact current image through the shared editing host.</summary>
    Task<bool> OpenTargetAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Captures all included pages once for new-document save or supported same-image stand replacement.</summary>
    Task<DocumentSaveResult?> SaveAllAsync(bool replace, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Owns the exact selected deletion view, confirmation, reservation and actual response.</summary>
    Task<DocumentImageDeletionResult?> DeleteTargetAsync(CancellationToken token) => throw new NotSupportedException();
    /// <summary>Reopens the original deletion request and observes only exact historical proof, never another mutation.</summary>
    Task<DocumentImageDeletionResult?> RecoverDeletionAsync(DocumentImageDeletionResult original, CancellationToken token) => throw new NotSupportedException();
    /// <summary>Connected review is available; this never grants an unavailable master mutation capability.</summary>
    bool CanReviewArchiveMutations => false;
    /// <summary>Reviews exact selected targets and returns a review-only observation without archive writes.</summary>
    Task<DocumentArchiveReviewOutcome> ReviewArchiveMutationAsync(DocumentArchiveReviewKind kind, CancellationToken token) => throw new NotSupportedException();
}

/// <summary>Portable development desktop commands/status and retryable close, independent of WPF and runtime implementations.</summary>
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

    /// <summary>Creates state without opening any dependencies/windows.</summary>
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

    /// <summary>Validates exact monotonic recovery, including an observation returned only through failed platform cleanup.</summary>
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
    /// <summary>Concise safe status, without paths/raw errors/document data.</summary>
    public string Status { get; private set; } = "Подготовка стенда…";
    /// <summary>Finite startup, retryable before successful initialization.</summary>
    public AsyncUiCommand InitializeCommand { get; }
    /// <summary>Owns new-document save review and actual close.</summary>
    public AsyncUiCommand SaveLocalCommand { get; }
    /// <summary>Owns fixture selection or registered editor reuse.</summary>
    public AsyncUiCommand OpenFaxCommand { get; }
    /// <summary>Owns current shared acquisition capture and save review.</summary>
    public AsyncUiCommand SaveFaxCommand { get; }
    /// <summary>Adds a rendition through the common execution gate; unresolved handles cannot be displaced.</summary>
    public AsyncUiCommand SaveRenditionCommand { get; }
    /// <summary>Owns first printed insertion or explicit all-matching replacement through the same gate.</summary>
    public AsyncUiCommand SavePrintedFormCommand { get; }
    /// <summary>Opens the exact complete result in the shared stand editor, never an assumed positive ID.</summary>
    public AsyncUiCommand OpenSavedCommand { get; }
    /// <summary>Owns the source page chooser and first subset save through actual window closure.</summary>
    public AsyncUiCommand SavePartCommand { get; }
    /// <summary>Opens or reopens the retained remainder without repeating the first save.</summary>
    public AsyncUiCommand RemainderCommand { get; }
    /// <summary>One captured actual observation, retained across cancelled windows and runtime reopening.</summary>
    public DocumentSaveResult? LastSaveResult { get; private set; }
    /// <summary>Latest actual complete target receipt; a cancelled/rejected next review does not erase target selection.</summary>
    /// <remarks>Separate from LastSaveResult's mandatory uncertainty hold. Every action still requires a current exact probe.
    /// This is one presentation selection, not a second journal or an authority inferred from an integer ID.</remarks>
    public DocumentSaveResult? ExistingTargetResult { get; private set; }
    /// <summary>Lazy scalar captions for the current committed rendition list; source bytes are never loaded here.</summary>
    public IReadOnlyList<string> CommittedImageCaptions => interaction.CommittedContent is { } current
        ? current.Images.Select(image => $"Изображение {image.ImageId}: {image.Pages} стр., {image.Format}" +
            (image.PrintedFormId is { } form ? $", печатная форма {form}" : "") +
            (current.MainImageId == image.ImageId ? " — основное" : "")).ToArray() : [];
    /// <summary>Opens checking for the original result, without a new source/save request.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Owned runtime restart retains the original handle and private evidence.</summary>
    public AsyncUiCommand ReopenCommand { get; }

    /// <summary>True only for a confirmed complete or proven no-effect observation; positive identities/Cancel alone never release recovery.</summary>
    /// <remarks>Shared by the portable root and stand adapter's direct-call admission. Does not probe or mutate a journal.
    /// A subset companion has its own explicit resolution requirement in addition to this originating result.</remarks>
    public static bool IsResolvedObservation(DocumentSaveResult? result) => result is null || !result.CleanupRequired && (result.IsComplete ||
        result is
        {
            Outcome: DocumentSaveOutcome.NotStarted or DocumentSaveOutcome.Rejected,
            Phase: DocumentSavePhase.Accepted or DocumentSavePhase.Aborted, Identities: null, Completed: DocumentSaveRequiredSteps.None
        });

    /// <summary>Refuses displacement before invoking any platform write; every returned/late observation is retained before cleanup errors propagate.</summary>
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
    /// <summary>View callback failures cannot leave admission busy forever or bypass the root's owned close observation.</summary>
    private void ObserveNotification(Action notify) { try { notify(); } catch (Exception error) { Failure(error); } }
    private void Failure(Exception error) { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Standalone desktop action failed with {ExceptionType}", error.GetType().Name); } catch { } }

    /// <summary>Shares one close observation; rejection/error permits a subsequent explicit attempt.</summary>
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
    /// <summary>Joins commands and reviews drafts before accepted platform disposal; every failure resolves its completion.</summary>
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
    /// <summary>Observed disposal refuses unresolved drafts instead of translating close into discard.</summary>
    public async ValueTask DisposeAsync()
    { if (!await PrepareCloseAsync()) throw new InvalidOperationException("Standalone close was refused."); }
}
