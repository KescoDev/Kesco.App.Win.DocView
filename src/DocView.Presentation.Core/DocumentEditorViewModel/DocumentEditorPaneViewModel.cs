using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>One inline editor's portable lifetime and pre-navigation guard, borrowing the desktop's shared draft host.</summary>
/// <remarks>Composition supplies acquisition, visual drain and resource release adapters. Every method is called on
/// the serialized presentation context. Entry owns its finite open command; this model observes opening/leave tasks,
/// cancels obsolete admission, and releases visuals before the shared lease. No UI object, persistence or codec enters
/// the model. External context invalidation hides the draft without discarding it; resolving that draft remains explicit.</remarks>
public sealed class DocumentEditorPaneViewModel : INotifyPropertyChanged, IContentTransitionGuard, IAsyncDisposable
{
    private readonly PreviewViewModel preview;
    private readonly Func<DocumentEditingOwnerKey, CancellationToken, Task<DocumentEditorViewModel>> acquire;
    private readonly Func<DocumentEditorViewModel, Task> drainVisual;
    private readonly Func<DocumentEditorViewModel, Task> release;
    private readonly ILogger logger;
    private CancellationTokenSource? openingCancellation;
    private Task? opening;
    private Task<bool>? leaving;
    private Task? disposal;
    private bool closed, suspended, resolving, interactionBlocked;
    private bool editorWasClosed;
    /// <summary>Currently owned editor, including a conflicted draft temporarily hidden by external context invalidation.</summary>
    public DocumentEditorViewModel? Editor { get; private set; }
    /// <summary>Captured origin/revision currently being acquired, for runtime notification/shutdown accounting only.</summary>
    public DocumentEditingOwnerKey? OpeningKey { get; private set; }
    /// <summary>True while entry or leave owns asynchronous resources; new entry is unavailable.</summary>
    public bool IsBusy => OpeningKey is not null || resolving;
    /// <summary>Admission also respects a context-changing owned dialog; it is not an editing permission grant.</summary>
    public bool CanEnterEditor => !closed && !suspended && !interactionBlocked && !IsBusy && Editor is null;
    /// <summary>Exact readonly context/revision match; old draft pixels must not appear under another document's header.</summary>
    public bool MatchesContext => Editor is { } editor && IsCurrent(editor.Key);
    /// <summary>Safe retained-draft/cleanup feedback; document names and paths never enter it.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Explicit return to browsing; Cancel in the review preserves the editor and its resources.</summary>
    public AsyncUiCommand CloseCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Creates an initially empty pane; acquisition and decoding remain lazy until the entry command.</summary>
    public DocumentEditorPaneViewModel(PreviewViewModel preview,
        Func<DocumentEditingOwnerKey, CancellationToken, Task<DocumentEditorViewModel>> acquire,
        Func<DocumentEditorViewModel, Task> drainVisual, Func<DocumentEditorViewModel, Task> release, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(preview); ArgumentNullException.ThrowIfNull(acquire);
        ArgumentNullException.ThrowIfNull(drainVisual); ArgumentNullException.ThrowIfNull(release); ArgumentNullException.ThrowIfNull(logger);
        this.preview = preview; this.acquire = acquire; this.drainVisual = drainVisual; this.release = release; this.logger = logger;
        CloseCommand = new(async (_, token) => { await PrepareNavigationAsync(token); }, logger,
            _ => !closed && !suspended && !IsBusy && Editor is not null,
            () => { Status = "Редактор не закрыт. Повторите действие после завершения обработки."; Changed(); });
        preview.PropertyChanged += PreviewChanged;
    }

    /// <summary>Admits one captured current image; a late acquisition after navigation is drained without displaying it.</summary>
    public async Task OpenAsync(DocumentEditingOwnerKey key, CancellationToken token)
    {
        if (closed || suspended || interactionBlocked || IsBusy) throw new InvalidOperationException("Editor pane is busy or closing.");
        if (Editor is not null)
        {
            if (Editor.Key == key && !Editor.IsClosed) return;
            if (!await PrepareNavigationAsync(token)) return;
        }
        token.ThrowIfCancellationRequested(); if (!IsCurrent(key)) throw new OperationCanceledException(token);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        openingCancellation = linked; OpeningKey = key; Status = ""; Changed();
        try { opening = OpenCoreAsync(key, linked.Token); await opening; }
        finally { openingCancellation = null; opening = null; OpeningKey = null; Changed(); }
    }

    private async Task OpenCoreAsync(DocumentEditingOwnerKey key, CancellationToken token)
    {
        var editor = await acquire(key, token);
        if (closed || suspended || token.IsCancellationRequested || !IsCurrent(key))
        { await release(editor); throw new OperationCanceledException(token); }
        Editor = editor; editorWasClosed = editor.IsClosed; editor.PropertyChanged += EditorChanged; Changed();
    }

    /// <summary>Resolves the original editor before workspace clears selection/media; overlapping callers join one owned leave.</summary>
    public Task<bool> PrepareNavigationAsync(CancellationToken token)
    {
        if (closed || suspended) return Task.FromResult(false);
        if (resolving) return leaving is { IsCompleted: false } pending ? pending.WaitAsync(token) : Task.FromResult(false);
        return leaving = LeaveOwnedAsync(token);
    }
    /// <inheritdoc />
    public Task<bool> CanLeaveAsync(ContentVariantTransition transition, CancellationToken token) =>
        transition.Context == preview.ContentContext && transition.DocumentId == preview.ContentDocumentId &&
        transition.Current == preview.SelectedVariant && transition.CurrentRevision == preview.SelectedImage
            ? PrepareNavigationAsync(token) : Task.FromResult(false);

    private async Task<bool> LeaveOwnedAsync(CancellationToken token)
    {
        resolving = true; Changed();
        try { return await LeaveAsync(token); }
        finally { resolving = false; Changed(); }
    }

    private async Task<bool> LeaveAsync(CancellationToken token)
    {
        // Opening remains owned by its entry command. Cancel and join it before deciding which published view to leave.
        openingCancellation?.Cancel();
        if (opening is { } pending)
        {
            try { await pending; }
            catch (OperationCanceledException) { }
            catch (Exception error) { logger.LogWarning("Inline editor admission ended with {ExceptionType}", error.GetType().Name); }
        }
        token.ThrowIfCancellationRequested();
        if (Editor is not { } editor) return true;
        Changed();
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            if (!await editor.PrepareLeaveAsync(EditingLeaveReason.Navigation, linked.Token)) return false;
            await ReleaseEditorAsync(editor); Status = ""; return true;
        }
        finally { Changed(); }
    }

    /// <summary>Stops entry during desktop shutdown before the common host collects all draft choices.</summary>
    public void SetSuspended(bool value) { suspended = value; if (value) openingCancellation?.Cancel(); Changed(); }
    /// <summary>Prevents re-entry during a context-changing child workflow after its original draft review (DIV-119).</summary>
    public void SetInteractionBlocked(bool value)
    { if (interactionBlocked == value) return; interactionBlocked = value; if (value) openingCancellation?.Cancel(); Changed(); }
    /// <summary>Joins an admitted open before the runtime starts shared-host shutdown review.</summary>
    public async Task DrainOpeningAsync()
    {
        if (opening is { } pending)
            try { await pending; }
            catch (OperationCanceledException) { }
            catch (Exception error) { logger.LogWarning("Inline editor admission ended with {ExceptionType}", error.GetType().Name); }
    }

    private bool IsCurrent(DocumentEditingOwnerKey key) => preview.ContentContext == key.Origin && preview.SelectedImage == key.Image && !preview.IsContentBusy;
    private void PreviewChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (OpeningKey is { } key && !IsCurrent(key)) openingCancellation?.Cancel();
        Status = Editor is not null && !MatchesContext ? "Черновик относится к прежнему изображению. Завершите работу с ним перед открытием другого редактора." : "";
        Changed();
    }
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    {
        bool nowClosed = Editor?.IsClosed == true;
        if (editorWasClosed == nowClosed) return;
        editorWasClosed = nowClosed; Changed();
    }
    private void Changed() { PropertyChanged?.Invoke(this, new(null)); CloseCommand.NotifyCanExecuteChanged(); }
    private async Task ReleaseEditorAsync(DocumentEditorViewModel editor)
    {
        await drainVisual(editor); await release(editor);
        editor.PropertyChanged -= EditorChanged;
        if (ReferenceEquals(Editor, editor)) Editor = null;
    }

    /// <summary>Drains after the runtime's shared shutdown approval; default dirty lease disposal still refuses an unreviewed draft.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        closed = true; openingCancellation?.Cancel(); await CloseCommand.DisposeAsync();
        if (leaving is { } leave)
            try { await leave; }
            catch (Exception error) { logger.LogWarning("Inline editor leave ended with {ExceptionType}", error.GetType().Name); }
        await DrainOpeningAsync();
        if (Editor is { } editor) await ReleaseEditorAsync(editor);
        preview.PropertyChanged -= PreviewChanged; Changed();
    }
}
