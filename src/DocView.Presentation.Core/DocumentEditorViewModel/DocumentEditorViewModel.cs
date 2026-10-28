using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Captured explicit local import selection; the technical adapter alone resolves its opaque token.</summary>
public sealed record EditorImportIntent(EditingImportSelection Source, ImmutableArray<int> SourcePages, Guid? BeforePage);

/// <summary>Source-space selection bound to its stable page and displayed graph revision; delayed menus cannot retarget another page.</summary>
public sealed record EditorCropIntent(Guid Page, long Revision, EditingRectangle SourceBounds);

/// <summary>Portable page editor state, typed commands and guarded view lifetime for one borrowed shared draft.</summary>
/// <remarks>Created on a serialized presentation context after the common host attaches this view. Selection,
/// current page and errors are window-local; edits/history/output choices belong to the Application owner. One
/// observed subscription pump consumes coalesced immutable snapshots; version checks reject delayed state after
/// a newer command receipt. Large metadata indexing runs in one cancellable owned slot away from the UI. No
/// path/SQL/native codec/WPF references. Active-frame requests use a separate owned slot and the owner queue;
/// borrowed bounded pixels are never proof of saved content. Platform adapters own visual composition, and
/// this state model alone does not constitute validated editor parity or a confirmed B13 save.</remarks>
public sealed partial class DocumentEditorViewModel : INotifyPropertyChanged, IAsyncDisposable, IContentTransitionGuard, ISignatureDocumentPreparation
{
    private readonly IEditorViewLifetime view;
    private readonly ILogger<DocumentEditorViewModel> logger;
    private readonly CancellationTokenSource lifetime = new();
    private readonly LatestOperation projectionSlot = new();
    private readonly List<AsyncUiCommand> commands = [];
    private readonly Task observer;
    private readonly HashSet<Guid> selection = [];
    private Projection? projection;
    private long requestedVersion = -1, stateVersion = -1;
    private bool running, projecting, resolving, closed;
    private Guid? activePage;
    private string status = "Подготовка состояния редактора…";
    private Task? disposal;
    /// <summary>Creates owned portable commands and starts one presentation-context snapshot consumer.</summary>
    public DocumentEditorViewModel(DocumentEditingViewLease view, ILogger<DocumentEditorViewModel> logger)
        : this(new HostedEditorViewLifetime(view), logger) { }
    /// <summary>Creates the same page editor for an explicitly owned local file without fake archive metadata.</summary>
    public DocumentEditorViewModel(IEditorViewLifetime view, ILogger<DocumentEditorViewModel> logger)
    {
        this.view = view ?? throw new ArgumentNullException(nameof(view)); this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        RotateClockwiseCommand = Command(_ => new RotateEditingPages(Selected(), 1), _ => HasIncludedSelection);
        RotateCounterclockwiseCommand = Command(_ => new RotateEditingPages(Selected(), -1), _ => HasIncludedSelection);
        FlipHorizontalCommand = Command(_ => new FlipEditingPagesHorizontal(Selected()), _ => HasIncludedSelection);
        FlipVerticalCommand = Command(_ => new FlipEditingPagesVertical(Selected()), _ => HasIncludedSelection);
        DeleteCommand = Command(_ => new DeleteEditingPages(Selected()), _ => HasIncludedSelection);
        RestoreCommand = Command(_ => new RestoreEditingPages(Selected()), _ => HasExcludedSelection);
        UncropCommand = Command(_ => new UncropEditingPages(Selected()), _ => HasIncludedSelection);
        EarlierCommand = Command(_ => new ShiftEditingPage(ActivePage!.Id, -1), _ => CanShift(-1));
        LaterCommand = Command(_ => new ShiftEditingPage(ActivePage!.Id, 1), _ => CanShift(1));
        UndoCommand = Command(_ => new UndoEditing(), _ => State?.Graph.CanUndo == true);
        RedoCommand = Command(_ => new RedoEditing(), _ => State?.Graph.CanRedo == true);
        CropCommand = Command(parameter => { var intent = (EditorCropIntent)parameter!; return new CropEditingPage(intent.Page, intent.Revision, intent.SourceBounds); },
            parameter => parameter is EditorCropIntent intent && ActivePage is { IsIncluded: true } page && page.Id == intent.Page &&
                State?.Graph.Revision == intent.Revision && page.Geometry.AllowsCrop(intent.SourceBounds));
        ColorCommand = Command(parameter => new ColorEditingPages(Selected(), (EditingColorMode)parameter!),
            parameter => HasIncludedSelection && parameter is EditingColorMode color && Enum.IsDefined(color));
        OutputCommand = Command(parameter => new ChangeEditingOutput((EditingOutputFormat)parameter!),
            parameter => parameter is EditingOutputFormat format && Enum.IsDefined(format));
        ImportCommand = Command(parameter => { var import = (EditorImportIntent)parameter!; return new InsertEditingPages(import.Source, import.SourcePages, import.BeforePage); },
            parameter => parameter is EditorImportIntent);
        InitializeAnnotationCommands();
        InitializeOutputCommands();
        InitializeOutputOptionsCommand();
        InitializeNavigationCommands();
        InitializeDisplayCommands();
        observer = ObserveAsync();
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Exact original authority/revision; never proof of present permission or successful save.</summary>
    public DocumentEditingOwnerKey Key => ArchiveKey ?? throw new InvalidOperationException("Acquisition editor has no archive key.");
    /// <summary>Actual archive identity for archive-only navigation/signing/save, otherwise absent.</summary>
    public DocumentEditingOwnerKey? ArchiveKey => view.ArchiveKey;
    /// <summary>Original registered acquisition for SaveAll/defaults, otherwise absent; not an output descriptor.</summary>
    public AcquiredFaxDocumentSaveSource? AcquisitionSource => view.Acquisition;
    /// <summary>Latest immutable shared graph, including soft-deleted rows for explicit restore.</summary>
    public DocumentEditingViewSnapshot? State => projection?.Change.State;
    /// <summary>Metadata rows only; the View must virtualize and request visible page frames separately.</summary>
    public IReadOnlyList<EditingPage> Pages => projection?.Change.State.Graph.Pages ?? ImmutableArray<EditingPage>.Empty;
    /// <summary>Indexed borrowed metadata for a stable ID, used to preserve virtualized offscreen selection.</summary>
    /// <remarks>Lookup performs no loading and grants no current editing/pixel authority. Commands and
    /// frame getters retain their immediate owner-publication checks; absent pages return null.</remarks>
    public EditingPage? FindPage(Guid id) => projection?.Page(id);
    /// <summary>Independent stable page identity; its source index does not change after reorder.</summary>
    public EditingPage? ActivePage => activePage is { } id && projection is { } current ? current.Page(id) : null;
    /// <summary>Independent selected stable IDs; changing selection creates no content/history mutation.</summary>
    public IReadOnlySet<Guid> SelectedPages => selection;
    /// <summary>Real draft difference from its initial checkpoint, independent of preview zoom/selection.</summary>
    public bool IsDirty => State?.Graph.IsDirty == true;
    /// <summary>Physical mutation availability, derived from shared current state and this view's lifetime.</summary>
    public bool CanEdit => !IsClosed && !IsBusy && !resolving && !commands.Any(command => command.IsRunning) && State?.Availability == DocumentEditingAvailability.Available;
    /// <summary>One observed command or metadata projection is active; UI input never overlaps a command in this view.</summary>
    public bool IsBusy => running || projecting || inspectingAnnotations;
    /// <summary>The subscription/registration ended; this does not assert that a dirty graph was saved.</summary>
    public bool IsClosed => closed || view.IsReleased;
    /// <summary>Save/discard/cancel or signing preparation is running; new commands are disabled.</summary>
    public bool IsResolving => resolving;
    /// <summary>Safe status, separate from native/provider exceptions and document contents.</summary>
    public string Status => status;
    /// <summary>Explains PDF mono rasterization before a selected-page colour choice; the View shows it beside those choices.</summary>
    /// <remarks>Only captured source geometry is examined. This is display state, not a save/permission receipt:
    /// PDF notes remain separate layers, while explicit Gray/BW replaces searchable text/vector base on output.
    /// Changing the colour intent back or undoing it retains the untouched original source.</remarks>
    public string? ColorConversionNotice => selection.Any(id => projection?.Page(id) is
    { IsIncluded: true, Geometry.Space: EditingCoordinateSpace.PdfPoints })
        ? "В PDF при выборе оттенков серого или чёрно-белого режима текст и векторная графика станут изображением. Заметки останутся отдельными; исходный файл сохранится."
        : null;
    /// <summary>Explains explicit PDF-to-TIFF source-grid rasterization beside output-format choices.</summary>
    /// <remarks>Presentation state only: native source/draft remain immutable, while TIFF cannot retain
    /// searchable base text or vectors. Unknown retained layers are refused by the worker rather than lost.</remarks>
    public string? OutputFormatNotice => projection?.HasIncludedPdf == true
        ? "При выборе TIFF страницы PDF станут изображениями: поиск по тексту и векторная графика не сохранятся. Поддерживаемые заметки останутся отдельными; исходный файл сохранится."
        : null;
    /// <summary>Clockwise physical rotation for all selected included pages, one shared undo action.</summary>
    public AsyncUiCommand RotateClockwiseCommand { get; }
    /// <summary>Counterclockwise physical rotation for the selected batch.</summary>
    public AsyncUiCommand RotateCounterclockwiseCommand { get; }
    /// <summary>Original-axis horizontal flip for the selected batch.</summary>
    public AsyncUiCommand FlipHorizontalCommand { get; }
    /// <summary>Original-axis vertical flip for the selected batch.</summary>
    public AsyncUiCommand FlipVerticalCommand { get; }
    /// <summary>Reversible page exclusion, including the last output page.</summary>
    public AsyncUiCommand DeleteCommand { get; }
    /// <summary>Restores selected excluded pages without changing their retained order.</summary>
    public AsyncUiCommand RestoreCommand { get; }
    /// <summary>Restores full source crop bounds for the selected batch.</summary>
    public AsyncUiCommand UncropCommand { get; }
    /// <summary>Moves the active included page before its previous included neighbour.</summary>
    public AsyncUiCommand EarlierCommand { get; }
    /// <summary>Moves the active included page after its next included neighbour.</summary>
    public AsyncUiCommand LaterCommand { get; }
    /// <summary>Shared whole-action undo, independent of which window created the action.</summary>
    public AsyncUiCommand UndoCommand { get; }
    /// <summary>Shared redo, disabled after a new meaningful editing action.</summary>
    public AsyncUiCommand RedoCommand { get; }
    /// <summary>Applies a native source-space EditingRectangle; selection mapping is explicitly separate.</summary>
    public AsyncUiCommand CropCommand { get; }
    /// <summary>Undoable selected-page color intent; encoder capability is validated during preparation.</summary>
    public AsyncUiCommand ColorCommand { get; }
    /// <summary>Undoable TIFF/PDF output intent; changing it does not create or save a file.</summary>
    public AsyncUiCommand OutputCommand { get; }
    /// <summary>Imports captured native source-page indices from an opaque picker selection.</summary>
    public AsyncUiCommand ImportCommand { get; }

    /// <summary>Sets one bounded window-local selection; invalid IDs leave the previous selection intact.</summary>
    public void SetSelection(IEnumerable<Guid> pages, Guid? active = null)
    {
        if (IsClosed || resolving || IsCommandRunning || projection is null) return;
        ArgumentNullException.ThrowIfNull(pages);
        var values = pages.Take(DocumentEditingState.MaximumPages + 1).ToArray();
        if (values.Length > DocumentEditingState.MaximumPages || values.Any(id => !projection.Indices.ContainsKey(id)) ||
            active is { } target && !projection.Indices.ContainsKey(target)) throw new ArgumentException("Invalid editor selection.", nameof(pages));
        var previous = activePage;
        selection.Clear(); selection.UnionWith(values); activePage = active ?? values.Cast<Guid?>().FirstOrDefault();
        pageNumberInput = null;
        DisplaySelectionChanged(previous, activePage);
        if (previous != activePage) { selectedAnnotation = null; InvalidateRenderedPage(); }
        Changed();
    }
    /// <summary>Maps displayed native geometry back to the original source exactly once; no clipping or pixel rounding is hidden here.</summary>
    /// <remarks>The View first removes DIP/zoom/scroll mapping. TIFF pixel quantization must be explicit before
    /// submitting CropCommand; PDF fractional points remain meaningful. Out-of-page input is rejected by Domain.</remarks>
    public EditingRectangle SelectionToSource(EditingRectangle displayedNativeSelection)
    {
        var page = ActivePage ?? throw new InvalidOperationException("No active editing page.");
        return page.Transform.SelectionToSource(displayedNativeSelection, page.Crop);
    }

    /// <summary>Captures a crop after explicit viewport/source conversion, only while its authorized displayed frame remains current.</summary>
    /// <remarks>No rounding or clipping is hidden here. Raster source bounds must already be integral;
    /// PDF points retain fractions. Command/queue checks reject a later graph change rather than recapturing it.</remarks>
    public EditorCropIntent CaptureCropIntent(EditingRectangle sourceBounds)
    {
        if (!CanEdit || ActivePage is not { IsIncluded: true } page || State is not { } state ||
            CurrentRenderedPage is not { } rendered || rendered.Page != page.Id || rendered.GraphRevision != state.Graph.Revision)
            throw new InvalidOperationException("Crop selection frame is not current.");
        if (!page.Geometry.AllowsCrop(sourceBounds)) throw new ArgumentException("Crop lies outside the native page.", nameof(sourceBounds));
        return new(page.Id, state.Graph.Revision, sourceBounds);
    }
    /// <summary>Explicit window/document leave; drains accepted local commands before reviewing the actual draft.</summary>
    /// <remarks>The caller's deadline bounds waiting, not the accepted commands themselves. On cancellation
    /// those commands remain owned and observed, the view stays attached, and a later leave reviews their final result.</remarks>
    public async Task<bool> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token)
    {
        if (view.IsReleased) return true;
        if (resolving) return false;
        resolving = true; Changed();
        try
        {
            await Task.WhenAll(commands.Select(command => command.ExecutionTask)).WaitAsync(token);
            InvalidateDetail();
            await detailSlot.CancelAndDrainAsync(token);
            var result = await view.PrepareLeaveAsync(reason, token); status = result.Error;
            if (result.Allowed) { closed = true; InvalidateThumbnails(); await view.Subscription.DisposeAsync(); }
            return result.Allowed;
        }
        finally { resolving = false; Changed(); }
    }
    /// <inheritdoc />
    public Task<bool> CanLeaveAsync(ContentVariantTransition transition, CancellationToken token)
    {
        if (view.IsReleased) return Task.FromResult(true);
        if (ArchiveKey is not { } key || transition.Context != key.Origin || transition.DocumentId != key.Image.DocumentId ||
            transition.Current != new DocumentContentKey(ContentVariantKind.Image, key.Image.ImageId) || transition.CurrentRevision != key.Image)
            return Task.FromResult(false);
        return PrepareLeaveAsync(EditingLeaveReason.Navigation, token);
    }
    /// <inheritdoc />
    public async Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        if (resolving || view.IsReleased || ArchiveKey is not { } key || scope.Origin != key.Origin ||
            scope.DocumentId != key.Image.DocumentId || scope.ImageId != key.Image.ImageId) return false;
        resolving = true; Changed();
        try
        {
            await Task.WhenAll(commands.Select(command => command.ExecutionTask));
            var result = await view.PrepareSignatureAsync(token); status = result.Error; return result.Allowed;
        }
        finally { resolving = false; Changed(); }
    }
    private bool HasIncludedSelection => projection is not null && selection.Any(id => projection.Page(id)?.IsIncluded == true);
    private bool HasExcludedSelection => projection is not null && selection.Any(id => projection.Page(id)?.IsIncluded == false);
    private ImmutableArray<Guid> Selected() => selection.ToImmutableArray();
    private bool CanShift(int direction)
    {
        if (ActivePage is not { IsIncluded: true } page || projection is null) return false;
        int index = ActiveIncludedIndex; return index >= 0 && index + direction >= 0 && index + direction < projection.Included.Length;
    }
    /// <summary>Creates a command owned by this view; availability changes are explicit, never WPF global requery.</summary>
    private AsyncUiCommand Command(Func<object?, EditingRequest> request, Predicate<object?> available)
    {
        var command = new AsyncUiCommand(async (parameter, token) =>
        {
            running = true; Changed();
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
                var action = request(parameter);
                if (action is PrepareEditingOutput) { preparedOutput = null; status = "Подготовка файла…"; Changed(); }
                var result = await view.DraftOwner.ExecuteAsync(action, linked.Token);
                if (result.State is not null) await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
                string? preparedStatus = ObservePreparedOutput(action, result);
                if (!view.IsReleased) status = result.Error ?? preparedStatus ?? result.Outcome switch
                {
                    EditingRequestOutcome.Busy => "Очередь действий заполнена. Повторите действие позже.",
                    EditingRequestOutcome.Cancelled => "Действие отменено; черновик сохранён.",
                    EditingRequestOutcome.TimedOut => "Превышено время действия; черновик сохранён.",
                    _ => State?.Graph.IsDirty == true ? "Есть несохранённые изменения изображения." : "Изображение не изменено."
                };
            }
            finally { running = false; Changed(); }
        }, logger, parameter => CanEdit && available(parameter), () => { status = "Не удалось выполнить действие редактора. Черновик сохранён."; Changed(); });
        command.PropertyChanged += CommandChanged;
        commands.Add(command); return command;
    }
    /// <summary>Consumes latest immutable state on this view's presentation context; its task is always joined on close.</summary>
    private async Task ObserveAsync()
    {
        try { await foreach (var change in view.Subscription.Changes(lifetime.Token)) await ApplyAsync(change); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            status = "Не удалось обновить редактор. Черновик остаётся у общего владельца.";
            try { logger.LogWarning("Editor view subscription failed with {ExceptionType}", error.GetType().Name); } catch { }
        }
        finally { closed = true; InvalidateRenderedPage(); InvalidateThumbnails(); Changed(); }
    }
    /// <summary>Projects only a newer shared version; cancelled or delayed indexing cannot replace current state.</summary>
    private Task ApplyAsync(DocumentEditingChange change)
    {
        if (view.IsReleased) return Task.CompletedTask;
        if (change.Version <= requestedVersion) return pendingProjection;
        requestedVersion = change.Version;
        if (change.IsClosed || change.State.Availability != DocumentEditingAvailability.Available)
        { preparedOutput = null; InvalidateRenderedPage(); InvalidateThumbnails(); }
        else if (change.State.Graph.Revision != State?.Graph.Revision)
        { preparedOutput = null; InvalidateRenderedPage(); thumbnailSlot.Cancel(); }
        if (change.IsClosed) { closed = true; Changed(); }
        var indexed = projection;
        return pendingProjection = projectionSlot.RunAsync(token => indexed is not null && indexed.Change.State.Graph.Pages == change.State.Graph.Pages
            ? Task.FromResult(indexed with { Change = change }) : Task.Run(() => Projection.Create(change, token), token), result =>
        {
            if (view.IsReleased || result.Change.Version <= stateVersion) return;
            var old = activePage; var previous = projection;
            bool wasIncluded = old is { } previousId && previous?.Page(previousId)?.IsIncluded == true;
            projection = result; stateVersion = result.Change.Version;
            if (previous?.Change.State.Graph.Pages != result.Change.State.Graph.Pages) pageNumberInput = null;
            selection.RemoveWhere(id => !result.Indices.ContainsKey(id));
            if (old is not { } id || result.Page(id) is not { } current || wasIncluded && !current.IsIncluded)
            {
                int near = old is { } previousPage ? result.Indices.GetValueOrDefault(previousPage, previous?.Indices.GetValueOrDefault(previousPage) ?? 0) : 0;
                activePage = result.NearestIncluded(near);
                selection.Clear(); if (activePage is { } selected) selection.Add(selected);
            }
            if (old != activePage) selectedAnnotation = null;
            DisplaySelectionChanged(old, activePage, previous?.Change.State.Graph.Pages != result.Change.State.Graph.Pages);
            status = result.Change.State.Availability != DocumentEditingAvailability.Available ?
                "Исходное изображение изменилось или стало недоступно. Черновик сохранён." :
                // Passive access/annotation publications do not invalidate a still-current physical preparation receipt.
                PreparedOutput is not null ? PreparedOutputStatus :
                result.Change.State.Graph.IsDirty ? "Есть несохранённые изменения изображения." : "Изображение не изменено.";
            Changed();
        }, _ => { status = "Не удалось обновить состояние редактора. Повторите загрузку состояния."; Changed(); },
            value => { projecting = value; Changed(); }, lifetime.Token);
    }
    // A command and the subscription can observe the same version. Both must join its actual projection.
    private Task pendingProjection = Task.CompletedTask;
    /// <summary>Explicitly refreshes/freeze-checks the same baseline; an external update never silently replaces the dirty owner.</summary>
    public async Task RevalidateAsync(CancellationToken token, bool refreshThumbnails = true)
    {
        if (view.IsReleased || resolving) return;
        var result = await view.DraftOwner.ExecuteAsync(new RevalidateEditing { RefreshThumbnails = refreshThumbnails }, token);
        if (result.State is not null) await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
        if (refreshThumbnails && result.State?.Availability == DocumentEditingAvailability.Available && visibleThumbnails.Count > 0)
            await SetThumbnailViewportAsync(visibleThumbnails.Select(row => row.Page).ToArray(), token, forceRefresh: true);
    }
    /// <summary>Notifies state/binding/command observers on the owning presentation context.</summary>
    private void Changed()
    { PropertyChanged?.Invoke(this, new(null)); foreach (var command in commands) command.NotifyCanExecuteChanged(); }
    /// <summary>Updates peer commands after the actual AsyncUiCommand completion, beyond the request delegate's finally.</summary>
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    /// <summary>Separates user actions from passive render/inspection phases for viewport cancellation and resumption.</summary>
    internal bool IsCommandRunning => running || commands.Any(command => command.IsRunning);
    /// <summary>Default teardown refuses the last dirty view; use PrepareLeave first for an explicit user decision.</summary>
    public ValueTask DisposeAsync()
    {
        if (disposal is { IsCompleted: true } && (!view.IsReleased || !disposal.IsCompletedSuccessfully)) disposal = null;
        return new(disposal ??= CloseAsync());
    }
    private async Task CloseAsync()
    {
        if (resolving) throw new DocumentContentException("Сначала завершите решение о черновике редактора.");
        resolving = true; Changed();
        try
        {
            await StopMetadataPreparationAsync();
            await Task.WhenAll(commands.Select(command => command.ExecutionTask));
            InvalidateDetail();
            await detailSlot.CancelAndDrainAsync();
            await view.DisposeAsync(); closed = true; pageDisplays.Clear();
            foreach (var command in commands) command.PropertyChanged -= CommandChanged;
            await lifetime.CancelAsync(); await Task.WhenAll(commands.Select(command => command.DisposeAsync().AsTask()));
            await view.Subscription.DisposeAsync(); await observer; await projectionSlot.DisposeAsync(); await renderSlot.DisposeAsync();
            await thumbnailSlot.DisposeAsync(); await detailSlot.DisposeAsync(); lifetime.Dispose();
        }
        finally { resolving = false; Changed(); }
    }
    /// <summary>Detached metadata index created outside UI; storage is bounded by the shared graph's page cap.</summary>
    private sealed record Projection(DocumentEditingChange Change, Dictionary<Guid, int> Indices, ImmutableArray<Guid> Included, ImmutableArray<int> IncludedIndices,
        bool HasIncludedPdf)
    {
        internal EditingPage? Page(Guid id) => Indices.TryGetValue(id, out int index) ? Change.State.Graph.Pages[index] : null;
        /// <summary>Next retained page in current order, or its preceding neighbour when deletion removed the final page.</summary>
        internal Guid? NearestIncluded(int position)
        {
            if (IncludedIndices.IsEmpty) return null;
            int found = IncludedIndices.BinarySearch(position); int next = found >= 0 ? found : ~found;
            return Included[Math.Min(next, Included.Length - 1)];
        }
        internal static Projection Create(DocumentEditingChange change, CancellationToken token)
        {
            var index = new Dictionary<Guid, int>(change.State.Graph.Pages.Length); var included = ImmutableArray.CreateBuilder<Guid>();
            var includedIndices = ImmutableArray.CreateBuilder<int>(); int position = 0; bool hasIncludedPdf = false;
            foreach (var page in change.State.Graph.Pages)
            {
                token.ThrowIfCancellationRequested(); index.Add(page.Id, position);
                if (page.IsIncluded)
                {
                    included.Add(page.Id); includedIndices.Add(position);
                    hasIncludedPdf |= page.Geometry.Space == EditingCoordinateSpace.PdfPoints;
                }
                position++;
            }
            return new(change, index, included.ToImmutable(), includedIndices.ToImmutable(), hasIncludedPdf);
        }
    }
}
