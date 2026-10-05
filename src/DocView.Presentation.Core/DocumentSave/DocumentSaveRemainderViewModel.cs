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

/// <summary>Portable owned SavePart remainder decision after the exact first-save completion, without resubmitting that save.</summary>
/// <remarks>Source default Save/Don't save/Open copy choices are preserved. Unproven source replacement is
/// unavailable; it never falls back to reduced file update. The currently supported discard/copy commands
/// leave the first save and original editor/source unchanged. Cancellation or a partial copy handoff retains
/// remainder ownership; after copy transfer, retry performs only cleanup, never opens another copy.
/// One serialized presentation-context action, common logging and observed command/prompt close. Closing
/// this model does not discard the remainder or a copy already transferred to its independent host.</remarks>
public sealed class DocumentSaveRemainderViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentSaveRemainders remainders;
    private readonly IDocumentSaveRemainderCopyHost? host;
    private readonly ILogger logger;
    private CancellationTokenSource? active;
    private DocumentDetachedCopy? pendingCopy;
    private Task? shutdown;
    private bool closing;

    /// <summary>Captures one first-operation identity without IO, lease transfer or automatic default action.</summary>
    public DocumentSaveRemainderViewModel(Guid firstOperationId, DocumentSaveRemainders remainders,
        ILogger<DocumentSaveRemainderViewModel> logger, IDocumentSaveRemainderCopyHost? host = null)
    {
        if (firstOperationId == Guid.Empty) throw new ArgumentException("Missing first-save identity.");
        FirstOperationId = firstOperationId; this.remainders = remainders ?? throw new ArgumentNullException(nameof(remainders));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); this.host = host;
        LoadCommand = new((_, ct) => LoadAsync(ct), logger, _ => !closing && !IsBusy && !Resolved);
        ApplyCommand = new((_, ct) => ApplyAsync(ct), logger, _ => CanApply);
        LoadCommand.PropertyChanged += CommandChanged; ApplyCommand.PropertyChanged += CommandChanged;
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
    /// <summary>Source replacement is unavailable until the original full remainder/CAS protocol is implemented.</summary>
    public bool CanSave => false;
    /// <summary>Explicit independent copy requires the native preparer/renderer and a concrete owned window host.</summary>
    public bool CanOpenCopy => remainders.CanOpenCopy && host is not null;
    /// <summary>Input may change only before actual copy handoff and while the owned action is idle.</summary>
    public bool CanChoose => !closing && !Resolved && !IsBusy && !CopyOpened;
    /// <summary>Only available, confirmed decisions are executable; recovery cleanup never repeats a copied-window handoff.</summary>
    public bool CanApply => !closing && !Resolved && !IsBusy && Remainder is not null &&
        Choice == DocumentSaveRemainderChoice.DontSave && (!OpenCopy || CanOpenCopy || CopyOpened);
    /// <summary>Whether either observed command currently owns the interaction.</summary>
    public bool IsBusy => LoadCommand.IsRunning || ApplyCommand.IsRunning;
    /// <summary>Concise status; private source data and raw dependency errors are excluded.</summary>
    public string Status { get; private set; } = "Проверка сохранения выбранных страниц.";
    /// <summary>Reads exact durable first-save evidence without repeating any save or source mutation.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Owns explicit discard/independent-copy handoff and observed cleanup.</summary>
    public AsyncUiCommand ApplyCommand { get; }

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
            Remainder = await remainders.ReadConfirmedAsync(FirstOperationId, request.Token);
            Status = "Выбранные страницы сохранены. Сохранение остатка в источник пока недоступно.";
        }
        catch (OperationCanceledException) { Status = "Проверка отменена. Остаток сохранён для дальнейшей обработки."; }
        catch (Exception error) { Failure(error, "Не удалось подтвердить первое сохранение. Остаток удерживается."); }
        finally { active = null; Changed(); }
    }
    private async Task ApplyAsync(CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request;
        try
        {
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
            Resolved = true; Status = CopyOpened ? "Копия открыта. Исходный документ сохранён без изменений." :
                "Исходный документ сохранён без изменений.";
        }
        catch (OperationCanceledException)
        { Status = CopyOpened ? "Копия открыта. Обработку остатка нужно завершить." : "Действие отменено. Остаток удерживается."; }
        catch (Exception error) { Failure(error, CopyOpened ? "Копия открыта. Не удалось освободить остаток." : "Не удалось обработать остаток. Первое сохранение не отменено."); }
        finally { active = null; Changed(); }
    }
    private void Failure(Exception error, string status)
    { try { logger.LogWarning("Remainder decision {OperationId} failed with {ExceptionType}", FirstOperationId, error.GetType().Name); } catch { } Status = status; }
    private void Changed()
    { LoadCommand.NotifyCanExecuteChanged(); ApplyCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }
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
            closing = true; CancelCurrent(); await Task.WhenAll(LoadCommand.DisposeAsync().AsTask(), ApplyCommand.DisposeAsync().AsTask());
            if (pendingCopy is not null) { await pendingCopy.DisposeAsync(); pendingCopy = null; }
            LoadCommand.PropertyChanged -= CommandChanged; ApplyCommand.PropertyChanged -= CommandChanged;
            Changed(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
