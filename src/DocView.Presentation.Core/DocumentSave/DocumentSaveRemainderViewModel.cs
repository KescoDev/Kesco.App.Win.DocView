using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Source SaveChanges choice for the remainder; Save retains its default even when capability is unavailable.</summary>
public enum DocumentSaveRemainderChoice
{
    /// <summary>Explicitly replace the original with its captured remaining pages through a separate proven protocol.</summary>
    Save,
    /// <summary>Keep the original unchanged and discard the private remainder, optionally after opening an independent copy.</summary>
    DontSave
}

/// <summary>Platform handoff to an independently owned copy window; no file, database or editing permission is inferred.</summary>
/// <remarks>Until true is returned, the caller owns the copy. False/error/cancellation must close and join any
/// created window first; true transfers ownership to the host after an actual ready window acknowledgment.
/// A late cancellation cannot turn an already completed transfer into false. The host closes the copy on its
/// own window close, and the root joins all copy windows before shutting down the shared renderer/provider.</remarks>
public interface IDocumentSaveRemainderCopyHost
{
    /// <summary>Opens a finite cancellable platform interaction and reports actual ownership transfer.</summary>
    Task<bool> OpenAsync(DocumentDetachedCopy copy, CancellationToken token);
}

/// <summary>Owned explicit confirmation of the fresh original-image/requisites review before the second stand save.</summary>
public interface IDocumentSaveRemainderReplacementInteraction
{
    /// <summary>Confirms this exact target/current-source capture; cancellation/close returns false after the actual prompt closes.</summary>
    Task<bool> ConfirmAsync(DocumentSaveRemainderReplacementReview review, CancellationToken token);
    /// <summary>Whether this host can present the existing exact-result completion workflow with fresh explicit approval.</summary>
    bool CanCompleteSecond => false;
    /// <summary>Owns the pinned second recovery/approval windows through actual closure; never dispatches the image again.</summary>
    Task CompleteSecondAsync(DocumentSaveResult original, CancellationToken token) => throw new NotSupportedException("Second completion view is unavailable.");
}

/// <summary>Portable owned SavePart remainder decision after the exact first-save completion, without resubmitting that save.</summary>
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

    /// <summary>Captures one first-operation identity without IO, lease transfer or automatic default action.</summary>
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
    /// <summary>Exact selected-page operation; no new document/image is identified by a window caption.</summary>
    public Guid FirstOperationId { get; }
    /// <summary>Confirmed private remainder descriptor only; replacement needs a separate current-source review.</summary>
    public DocumentSaveRemainder? Remainder { get; private set; }
    /// <summary>Source default choice; opening this model does not execute it.</summary>
    public DocumentSaveRemainderChoice Choice { get; private set; } = DocumentSaveRemainderChoice.Save;
    /// <summary>Explicit Don't save/Open copy checkbox; it is never a substitute for source replacement.</summary>
    public bool OpenCopy { get; private set; }
    /// <summary>Actual platform ownership transfer; a prepared handle alone is not an opened window.</summary>
    public bool CopyOpened { get; private set; }
    /// <summary>True only after private remainder cleanup completes, without altering the first saved document.</summary>
    public bool Resolved { get; private set; }
    /// <summary>Stand second-save capability only; unproven native/local replacement never becomes available through this flag.</summary>
    public bool CanSave => !firstAborted && replacement is not null;
    /// <summary>Actual second-submit barrier; it pins readonly recovery rather than another source overwrite.</summary>
    public bool SecondSubmitted { get; private set; }
    /// <summary>Observed distinct second result; its failure never rewrites the successful first result.</summary>
    public DocumentSaveResult? SecondResult { get; private set; }
    /// <summary>Explicit independent copy requires the native preparer/renderer and a concrete owned window host.</summary>
    public bool CanOpenCopy => !firstAborted && remainders.CanOpenCopy && host is not null;
    /// <summary>Input may change only before actual copy handoff and while the owned action is idle.</summary>
    public bool CanChoose => !closing && !Resolved && !IsBusy && !CopyOpened &&
        (!SecondSubmitted || SecondKnownNoEffects);
    private bool SecondKnownNoEffects => SecondResult?.Phase == DocumentSavePhase.Aborted ||
        replacement?.HasConfirmedNoEffects(FirstOperationId) == true;
    /// <summary>Only available, confirmed decisions are executable; recovery cleanup never repeats a copied-window handoff.</summary>
    public bool CanApply => !closing && !Resolved && !IsBusy && (Remainder is not null || firstAborted) &&
        (Choice == DocumentSaveRemainderChoice.Save ? CanSave && (!SecondSubmitted || SecondResult?.IsComplete == true) :
            (!SecondSubmitted || CanChoose) && (!OpenCopy || CanOpenCopy || CopyOpened));
    /// <summary>Whether either observed command currently owns the interaction.</summary>
    public bool IsBusy => LoadCommand.IsRunning || ApplyCommand.IsRunning || RecoverCommand.IsRunning || CompleteSecondCommand.IsRunning;
    /// <summary>Concise status; private source data and raw dependency errors are excluded.</summary>
    public string Status { get; private set; } = "Проверка сохранения выбранных страниц.";
    /// <summary>Reads exact durable first-save evidence without repeating any save or source mutation.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Owns explicit discard/independent-copy handoff and observed cleanup.</summary>
    public AsyncUiCommand ApplyCommand { get; }
    /// <summary>Reconciles only the exact second operation; never dispatches or reconstructs it.</summary>
    public AsyncUiCommand RecoverCommand { get; }
    /// <summary>Explicit existing missing-group completion of the pinned second operation, followed by independent canonical recheck.</summary>
    public AsyncUiCommand CompleteSecondCommand { get; }

    /// <summary>Chooses the source radio action; raw source replacement never runs through this setter.</summary>
    public void Choose(DocumentSaveRemainderChoice value)
    { if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value)); if (!CanChoose) return; Choice = value; Changed(); }
    /// <summary>Changes only the Don't save/Open copy choice while that concrete capability is available.</summary>
    public void ChooseOpenCopy(bool value)
    { if (!CanChoose || Choice != DocumentSaveRemainderChoice.DontSave || value && !CanOpenCopy) return; OpenCopy = value; Changed(); }
    /// <summary>Requests cooperative cancellation; the owner still joins every pending interaction.</summary>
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
            // A view receipt alone is insufficient: only the original pinned Application capture can authorize cleanup.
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

    /// <summary>Cancels and joins commands/window handoff, then closes only a copy still owned here; remainder evidence is retained.</summary>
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
