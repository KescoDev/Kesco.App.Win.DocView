using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Зафиксированный явный выбор локального импорта; только технический адаптер разрешает его непрозрачный маркер.</summary>
public sealed record EditorImportIntent(EditingImportSelection Source, ImmutableArray<int> SourcePages, Guid? BeforePage);

/// <summary>Выделение в координатах источника связано с устойчивой страницей и показанной версией графа; запоздавшее меню не может выбрать другую страницу.</summary>
public sealed record EditorCropIntent(Guid Page, long Revision, EditingRectangle SourceBounds);

/// <summary>Независимое состояние редактора страниц, типизированные команды и контролируемое время жизни представления для общего черновика, переданного без владения.</summary>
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
    /// <summary>Создаёт собственные независимые команды и запускает одного потребителя снимков в контексте представления.</summary>
    public DocumentEditorViewModel(DocumentEditingViewLease view, ILogger<DocumentEditorViewModel> logger)
        : this(new HostedEditorViewLifetime(view), logger) { }
    /// <summary>Создаёт такой же редактор страниц для явно принадлежащего ему локального файла без фиктивных архивных метаданных.</summary>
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
    /// <summary>Точные исходные полномочия и версия; не подтверждают текущие права или успешное сохранение.</summary>
    public DocumentEditingOwnerKey Key => ArchiveKey ?? throw new InvalidOperationException("Acquisition editor has no archive key.");
    /// <summary>Действительный архивный идентификатор для архивной навигации, подписания и сохранения; иначе отсутствует.</summary>
    public DocumentEditingOwnerKey? ArchiveKey => view.ArchiveKey;
    /// <summary>Исходное зарегистрированное получение для SaveAll и значений по умолчанию; иначе отсутствует. Не является описанием результата.</summary>
    public AcquiredFaxDocumentSaveSource? AcquisitionSource => view.Acquisition;
    /// <summary>Последний неизменяемый общий граф, включая помеченные удалёнными строки для явного восстановления.</summary>
    public DocumentEditingViewSnapshot? State => projection?.Change.State;
    /// <summary>Только строки метаданных; представление должно виртуализировать их и отдельно запрашивать изображения видимых страниц.</summary>
    public IReadOnlyList<EditingPage> Pages => projection?.Change.State.Graph.Pages ?? ImmutableArray<EditingPage>.Empty;
    /// <summary>Индексированные метаданные по устойчивому идентификатору без передачи владения, сохраняющие выделение за пределами видимой области.</summary>
    /// <remarks>Lookup performs no loading and grants no current editing/pixel authority. Commands and
    /// frame getters retain their immediate owner-publication checks; absent pages return null.</remarks>
    public EditingPage? FindPage(Guid id) => projection?.Page(id);
    /// <summary>Независимый устойчивый идентификатор страницы; исходный индекс не меняется при перестановке.</summary>
    public EditingPage? ActivePage => activePage is { } id && projection is { } current ? current.Page(id) : null;
    /// <summary>Независимые устойчивые идентификаторы выделенных страниц; смена выделения не изменяет содержимое и историю.</summary>
    public IReadOnlySet<Guid> SelectedPages => selection;
    /// <summary>Фактическое отличие черновика от начальной контрольной точки, независимое от масштаба и выделения просмотра.</summary>
    public bool IsDirty => State?.Graph.IsDirty == true;
    /// <summary>Доступность физического изменения, определяемая общим текущим состоянием и временем жизни представления.</summary>
    public bool CanEdit => !IsClosed && !IsBusy && !resolving && !commands.Any(command => command.IsRunning) && State?.Availability == DocumentEditingAvailability.Available;
    /// <summary>Выполняется одна наблюдаемая команда или проекция метаданных; ввод пользователя не перекрывает команду в этом представлении.</summary>
    public bool IsBusy => running || projecting || inspectingAnnotations;
    /// <summary>Подписка или регистрация завершена; это не означает сохранения изменённого графа.</summary>
    public bool IsClosed => closed || view.IsReleased;
    /// <summary>Выполняется сохранение, отказ от изменений, отмена или подготовка подписи; новые команды отключены.</summary>
    public bool IsResolving => resolving;
    /// <summary>Безопасное сообщение состояния, отделённое от исключений внешнего кода и поставщика и содержимого документа.</summary>
    public string Status => status;
    /// <summary>Объясняет монохромную растеризацию PDF до выбора цвета выделенной страницы; представление показывает пояснение рядом с вариантами.</summary>
    /// <remarks>Only captured source geometry is examined. This is display state, not a save/permission receipt:
    /// PDF notes remain separate layers, while explicit Gray/BW replaces searchable text/vector base on output.
    /// Changing the colour intent back or undoing it retains the untouched original source.</remarks>
    public string? ColorConversionNotice => selection.Any(id => projection?.Page(id) is
    { IsIncluded: true, Geometry.Space: EditingCoordinateSpace.PdfPoints })
        ? "В PDF при выборе оттенков серого или чёрно-белого режима текст и векторная графика станут изображением. Заметки останутся отдельными; исходный файл сохранится."
        : null;
    /// <summary>Объясняет явную растеризацию PDF в TIFF по сетке источника рядом с выбором выходного формата.</summary>
    /// <remarks>Presentation state only: native source/draft remain immutable, while TIFF cannot retain
    /// searchable base text or vectors. Unknown retained layers are refused by the worker rather than lost.</remarks>
    public string? OutputFormatNotice => projection?.HasIncludedPdf == true
        ? "При выборе TIFF страницы PDF станут изображениями: поиск по тексту и векторная графика не сохранятся. Поддерживаемые заметки останутся отдельными; исходный файл сохранится."
        : null;
    /// <summary>Физический поворот всех выделенных включённых страниц по часовой стрелке как одно общее отменяемое действие.</summary>
    public AsyncUiCommand RotateClockwiseCommand { get; }
    /// <summary>Физический поворот выделенной группы против часовой стрелки.</summary>
    public AsyncUiCommand RotateCounterclockwiseCommand { get; }
    /// <summary>Горизонтальное отражение выделенной группы относительно исходных осей.</summary>
    public AsyncUiCommand FlipHorizontalCommand { get; }
    /// <summary>Вертикальное отражение выделенной группы относительно исходных осей.</summary>
    public AsyncUiCommand FlipVerticalCommand { get; }
    /// <summary>Обратимое исключение страниц, включая последнюю выходную страницу.</summary>
    public AsyncUiCommand DeleteCommand { get; }
    /// <summary>Восстанавливает выделенные исключённые страницы с сохранением их порядка.</summary>
    public AsyncUiCommand RestoreCommand { get; }
    /// <summary>Восстанавливает полные исходные границы обрезки выделенной группы.</summary>
    public AsyncUiCommand UncropCommand { get; }
    /// <summary>Перемещает активную включённую страницу перед предыдущей включённой соседней страницей.</summary>
    public AsyncUiCommand EarlierCommand { get; }
    /// <summary>Перемещает активную включённую страницу после следующей включённой соседней страницы.</summary>
    public AsyncUiCommand LaterCommand { get; }
    /// <summary>Общая отмена целого действия независимо от окна, создавшего его.</summary>
    public AsyncUiCommand UndoCommand { get; }
    /// <summary>Общий повтор действия, недоступный после нового содержательного редактирования.</summary>
    public AsyncUiCommand RedoCommand { get; }
    /// <summary>Применяет EditingRectangle в собственных координатах источника; преобразование выделения выполняется отдельно.</summary>
    public AsyncUiCommand CropCommand { get; }
    /// <summary>Отменяемое намерение выбора цвета страницы; возможности кодирования проверяются при подготовке.</summary>
    public AsyncUiCommand ColorCommand { get; }
    /// <summary>Отменяемое намерение вывода в TIFF/PDF; смена формата не создаёт и не сохраняет файл.</summary>
    public AsyncUiCommand OutputCommand { get; }
    /// <summary>Импортирует зафиксированные исходные индексы страниц из непрозрачного результата выбора.</summary>
    public AsyncUiCommand ImportCommand { get; }

    /// <summary>Задаёт одно ограниченное выделение окна; неверные идентификаторы сохраняют прежнее выделение.</summary>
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
    /// <summary>Однократно переводит показанную геометрию в исходные координаты; скрытой обрезки и округления пикселей здесь нет.</summary>
    /// <remarks>The View first removes DIP/zoom/scroll mapping. TIFF pixel quantization must be explicit before
    /// submitting CropCommand; PDF fractional points remain meaningful. Out-of-page input is rejected by Domain.</remarks>
    public EditingRectangle SelectionToSource(EditingRectangle displayedNativeSelection)
    {
        var page = ActivePage ?? throw new InvalidOperationException("No active editing page.");
        return page.Transform.SelectionToSource(displayedNativeSelection, page.Crop);
    }

    /// <summary>Фиксирует обрезку после явного преобразования координат области просмотра в исходные, только пока разрешённое показанное изображение актуально.</summary>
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
    /// <summary>Явный выход из окна или документа; дожидается принятых локальных команд до проверки фактического черновика.</summary>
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
    /// <summary>Создаёт команду этого представления; доступность меняется явно без глобального повторного опроса WPF.</summary>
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
    /// <summary>Получает последнее неизменяемое состояние в контексте представления; при закрытии всегда ожидается завершение задачи.</summary>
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
    /// <summary>Отображает только более новую общую версию; отменённая или задержанная индексация не заменяет текущее состояние.</summary>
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
                // Пассивные публикации доступа и аннотаций не делают недействительным ещё актуальное подтверждение физической подготовки.
                PreparedOutput is not null ? PreparedOutputStatus :
                result.Change.State.Graph.IsDirty ? "Есть несохранённые изменения изображения." : "Изображение не изменено.";
            Changed();
        }, _ => { status = "Не удалось обновить состояние редактора. Повторите загрузку состояния."; Changed(); },
            value => { projecting = value; Changed(); }, lifetime.Token);
    }
    // A command and the subscription can observe the same version. Both must join its actual projection.
    private Task pendingProjection = Task.CompletedTask;
    /// <summary>Явно обновляет и проверяет фиксацию той же исходной версии; внешнее обновление не заменяет владельца несохранённых изменений молча.</summary>
    public async Task RevalidateAsync(CancellationToken token, bool refreshThumbnails = true)
    {
        if (view.IsReleased || resolving) return;
        var result = await view.DraftOwner.ExecuteAsync(new RevalidateEditing { RefreshThumbnails = refreshThumbnails }, token);
        if (result.State is not null) await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
        if (refreshThumbnails && result.State?.Availability == DocumentEditingAvailability.Available && visibleThumbnails.Count > 0)
            await SetThumbnailViewportAsync(visibleThumbnails.Select(row => row.Page).ToArray(), token, forceRefresh: true);
    }
    /// <summary>Уведомляет наблюдателей состояния, привязок и команд в контексте владельца представления.</summary>
    private void Changed()
    { PropertyChanged?.Invoke(this, new(null)); foreach (var command in commands) command.NotifyCanExecuteChanged(); }
    /// <summary>Обновляет связанные команды после фактического завершения AsyncUiCommand, за пределами finally делегата запроса.</summary>
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    /// <summary>Отделяет действия пользователя от пассивного отображения и исследования для отмены и возобновления области просмотра.</summary>
    internal bool IsCommandRunning => running || commands.Any(command => command.IsRunning);
    /// <summary>Обычное освобождение отказывается закрывать последнее изменённое представление; сначала нужен PrepareLeave для явного решения пользователя.</summary>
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
    /// <summary>Отдельный индекс метаданных создаётся вне потока интерфейса; размер ограничен пределом страниц общего графа.</summary>
    private sealed record Projection(DocumentEditingChange Change, Dictionary<Guid, int> Indices, ImmutableArray<Guid> Included, ImmutableArray<int> IncludedIndices,
        bool HasIncludedPdf)
    {
        internal EditingPage? Page(Guid id) => Indices.TryGetValue(id, out int index) ? Change.State.Graph.Pages[index] : null;
        /// <summary>Следующая сохранённая страница в текущем порядке либо предыдущая, если удалена последняя.</summary>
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
