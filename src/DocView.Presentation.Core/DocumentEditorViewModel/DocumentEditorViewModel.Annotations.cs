using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Зафиксированный черновик диалога; позднее подтверждение интерфейса не может неявно подставить новую страницу или версию.</summary>
public sealed record EditorAnnotationIntent(Guid Page, long Revision, EditingAnnotation Mark);
/// <summary>Зафиксированное перемещение или изменение размера в исходных координатах отдельно от подтверждения изменения стиля или автора.</summary>
public sealed record EditorAnnotationMove(Guid Page, long Revision, Guid Mark, EditingRectangle Bounds);

/// <summary>Независимые от среды команды аннотаций и локальное состояние выбора и фильтра окна; собственное декодирование и полномочия остаются за Application.</summary>
public sealed partial class DocumentEditorViewModel
{
    /// <summary>Читает полный каталог документа через последовательную очередь общего владельца с проверкой доступа.</summary>
    /// <remarks>The detached groups dialog owns/awaits this task and cancels it before editor disposal. No new
    /// viewport demand or history is created. The current publication is checked again after state projection;
    /// delayed results cannot expose labels from a replaced/revoked draft. This method requires the view context.</remarks>
    public async Task<ImmutableHashSet<string>> ReadAnnotationGroupsAsync(long expectedRevision, CancellationToken token)
    {
        if (!IsRevisionCurrent(expectedRevision)) throw new DocumentContentException("Состояние редактора изменилось. Откройте список групп заново.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, view.DraftOwner.Lifetime);
        var result = await view.DraftOwner.ExecuteAsync(new ReadEditingAnnotationGroups(expectedRevision), linked.Token);
        if (result.State is not null) await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
        linked.Token.ThrowIfCancellationRequested();
        if (result.Outcome != EditingRequestOutcome.Unchanged || result.AnnotationGroups is null || !IsRevisionCurrent(expectedRevision))
            throw new DocumentContentException("Полный список групп заметок недоступен. Откройте диалог заново или повторите чтение.");
        return result.AnnotationGroups;
    }

    private Guid? selectedAnnotation;
    private EditingAnnotationView annotationView = new();
    private long annotationViewRevision;
    private bool inspectingAnnotations;

    /// <summary>Загруженные метаданные с действующими полномочиями либо null, если они не исследованы, устарели, отозваны или закрыты; владение частным черновиком сохраняется.</summary>
    public EditingPageAnnotations? ActiveAnnotations
    {
        get
        {
            if (IsClosed || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
                ActivePage is not { } page || State is not { Availability: DocumentEditingAvailability.Available } state) return null;
            var current = view.Subscription.Current;
            if (current.IsClosed || current.State.Availability != DocumentEditingAvailability.Available || current.State.Graph.Revision != state.Graph.Revision)
                return null;
            return state.Graph.Annotations?.GetValueOrDefault(page.Id);
        }
    }
    /// <summary>Локальный фильтр окна, не связанный с сохранёнными Keep, Burn, Remove или текущими правами.</summary>
    public EditingAnnotationView AnnotationView => annotationView;
    /// <summary>Локальный идентификатор сброса окна даже при равном значении вновь переданного фильтра.</summary>
    internal long AnnotationViewRevision => annotationViewRevision;
    /// <summary>Отложенное представление метаданных видимых слоёв; представление владеет виртуализацией и последующей ограниченной отрисовкой вида.</summary>
    public IEnumerable<EditingAnnotation> VisibleAnnotations => EditingAnnotationOrder.BackToFront(
        ActiveAnnotations?.Marks ?? ImmutableArray<EditingAnnotation>.Empty).Where(annotationView.Includes);
    /// <summary>Выбранная видимая сохранённая пометка; скрытый, удалённый или принадлежащий другой странице идентификатор не даёт права правки.</summary>
    public EditingAnnotation? SelectedAnnotation => selectedAnnotation is { } id ?
        ActiveAnnotations?.Marks.FirstOrDefault(mark => mark.Id == id && annotationView.Includes(mark)) : null;
    /// <summary>Загружает аннотации только активной включённой страницы через наблюдаемую очередь владельца.</summary>
    public AsyncUiCommand InspectAnnotationsCommand { get; private set; } = null!;
    /// <summary>Фиксирует результат одного диалога маркера, рамки, текста или заметки по сохранённому снимку с назначением проверенного автора в Application.</summary>
    public AsyncUiCommand AddAnnotationCommand { get; private set; } = null!;
    /// <summary>Фиксирует один полный снимок диалога стиля, включая толщину, текст и шрифт, в общей истории отмены.</summary>
    public AsyncUiCommand EditAnnotationCommand { get; private set; } = null!;
    /// <summary>Применяет одно зафиксированное перемещение или изменение размера в координатах источника без изменения прежней метки группы.</summary>
    public AsyncUiCommand MoveAnnotationCommand { get; private set; } = null!;
    /// <summary>Явно удаляет выбранный видимый известный слой одним обратимым действием пользователя.</summary>
    public AsyncUiCommand RemoveAnnotationCommand { get; private set; } = null!;
    /// <summary>Меняет вывод аннотаций выбранных включённых страниц без учёта фильтров просмотра.</summary>
    public AsyncUiCommand AnnotationOutputCommand { get; private set; } = null!;
    /// <summary>Меняет намерение вывода штампа Burn или Remove выбранных включённых страниц; штамп базы данных не выдумывается.</summary>
    public AsyncUiCommand StampOutputCommand { get; private set; } = null!;

    /// <summary>Подключает независимые типизированные команды к тому же владению командами, наблюдению ошибок и завершению, что и правка страниц.</summary>
    private void InitializeAnnotationCommands()
    {
        InspectAnnotationsCommand = Command(_ => new ReadEditingAnnotations(ActivePage!.Id, State!.Graph.Revision),
            _ => ActivePage is { IsIncluded: true } && ActiveAnnotations is null);
        AddAnnotationCommand = Command(parameter =>
        { var intent = (EditorAnnotationIntent)parameter!; return new AddEditingAnnotation(intent.Page, intent.Revision, intent.Mark); },
            parameter => parameter is EditorAnnotationIntent intent && IsCurrentAnnotationIntent(intent.Page, intent.Revision) &&
                intent.Mark is { CanEdit: true, SourceOrdinal: null, IsRemoved: false } && intent.Mark.IsAuthoringKind);
        EditAnnotationCommand = Command(parameter =>
        { var intent = (EditorAnnotationIntent)parameter!; return new EditEditingAnnotation(intent.Page, intent.Revision, intent.Mark); },
            parameter => parameter is EditorAnnotationIntent intent && IsCurrentAnnotationIntent(intent.Page, intent.Revision) &&
                SelectedAnnotation is { CanEdit: true } selected && selected.Id == intent.Mark?.Id);
        MoveAnnotationCommand = Command(parameter =>
        { var intent = (EditorAnnotationMove)parameter!; return new MoveEditingAnnotation(intent.Page, intent.Revision, intent.Mark, intent.Bounds); },
            parameter => parameter is EditorAnnotationMove intent && IsCurrentAnnotationIntent(intent.Page, intent.Revision) &&
                SelectedAnnotation is { CanEdit: true } selected && selected.Id == intent.Mark);
        RemoveAnnotationCommand = Command(_ => new RemoveEditingAnnotations(ActivePage!.Id, State!.Graph.Revision, [SelectedAnnotation!.Id]),
            _ => ActivePage is { IsIncluded: true } && SelectedAnnotation is not null);
        AnnotationOutputCommand = Command(parameter => new ChangeEditingAnnotationOutput(Selected(), (EditingAnnotationOutput)parameter!),
            parameter => HasIncludedSelection && parameter is EditingAnnotationOutput output && Enum.IsDefined(output));
        StampOutputCommand = Command(parameter => new ChangeEditingStampOutput(Selected(), (EditingStampOutput)parameter!),
            parameter => HasIncludedSelection && parameter is EditingStampOutput output && Enum.IsDefined(output));
    }

    /// <summary>Фиксирует новый черновик диалога в исходных единицах; отмена оставляет это частное значение незаписанным.</summary>
    /// <remarks>View translates viewport selection through SelectionToSource first. Current author is never
    /// supplied by a UI string. Application/Domain validate actual bounds, encoding and current authority later.</remarks>
    public EditorAnnotationIntent CreateAnnotationIntent(EditingAnnotationKind kind, EditingRectangle sourceBounds,
        EditingAnnotationStyle style, string? text = null)
    {
        if (!CanEdit || ActivePage is not { IsIncluded: true } page || ActiveAnnotations is null || State is null)
            throw new InvalidOperationException("Annotation page is not ready.");
        var mark = new EditingAnnotation(Guid.NewGuid(), null, kind, sourceBounds, Style: style, Text: text, CanEdit: true);
        mark.Validate(); return new(page.Id, State.Graph.Revision, mark);
    }
    /// <summary>Фиксирует точные выбранную пометку и версию для диалога стиля; исходное и общее состояние ещё не меняется.</summary>
    public EditorAnnotationIntent CaptureSelectedAnnotation()
    {
        if (!CanEdit || ActivePage is not { IsIncluded: true } page || SelectedAnnotation is not { CanEdit: true } mark || State is null)
            throw new InvalidOperationException("Selected annotation is not editable.");
        return new(page.Id, State.Graph.Revision, mark);
    }
    /// <summary>Меняет только выбранный слой этого представления; неисследованный, скрытый или удалённый идентификатор сохраняет прежний выбор.</summary>
    public void SelectAnnotation(Guid? id)
    {
        if (IsClosed || resolving) return;
        if (id is { } selected && !VisibleAnnotations.Any(mark => mark.Id == selected))
            throw new ArgumentException("Annotation is not visible in this page.", nameof(id));
        selectedAnnotation = id; Changed();
    }
    /// <summary>Меняет только фильтр этого представления с ограниченными порядковыми группами; скрытые слои сохраняются при отмене и выводе.</summary>
    public void SetAnnotationView(EditingAnnotationView value)
    {
        ArgumentNullException.ThrowIfNull(value);
        value.Validate();
        if (IsClosed || resolving) return;
        annotationView = value with { Groups = value.Groups?.WithComparer(StringComparer.Ordinal) };
        annotationViewRevision++; InvalidateRenderedPage();
        if (SelectedAnnotation is null) selectedAnnotation = null;
        Changed();
    }
    /// <summary>Применяет локальный выбор просмотра отдельной группы, только если исходная область действия сохранилась после фактического закрытия потомка.</summary>
    public bool TryApplyAnnotationView(EditorAnnotationViewIntent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (!IsRevisionCurrent(intent.Revision) || ActivePage?.Id != intent.Page) return false;
        SetAnnotationView(intent.View); return true;
    }
    /// <summary>Зафиксированный диалог может работать только с текущими исследованными включённой страницей и версией.</summary>
    internal bool IsCurrentAnnotationIntent(Guid page, long revision) => IsCurrentPageIntent(page, revision) && ActiveAnnotations is not null;

    /// <summary>Проверяет отражённую и непосредственную публикацию владельца перед пассивными запросами области просмотра, не предоставляя права изменения.</summary>
    internal bool IsCurrentPageIntent(Guid page, long revision)
    {
        if (IsClosed || resolving || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
            ActivePage is not { IsIncluded: true } active || active.Id != page ||
            State is not { Availability: DocumentEditingAvailability.Available } state || state.Graph.Revision != revision) return false;
        var current = view.Subscription.Current;
        return !current.IsClosed && current.State.Availability == DocumentEditingAvailability.Available && current.State.Graph.Revision == revision;
    }

    /// <summary>Одно отложенное исследование координатора перед его активным кадром; отменяется через ту же очередь владельца с проверкой доступа.</summary>
    /// <remarks>Only EditorViewportLoadCoordinator calls this on the serialized presentation context and awaits it.
    /// Shared hydration advances revision without dirty. Its publication may cancel this captured viewport demand;
    /// the next demand uses the new revision. No independent decoder/task, timer or UI author lookup is introduced.</remarks>
    internal async Task<bool> LoadActiveAnnotationsAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Content");
        token.ThrowIfCancellationRequested();
        if (ActiveAnnotations is not null) return true;
        if (!CanEdit || ActivePage is not { IsIncluded: true } page || State is not { } state ||
            !IsCurrentPageIntent(page.Id, state.Graph.Revision)) return false;
        inspectingAnnotations = true; Changed();
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, view.DraftOwner.Lifetime);
            var result = await view.DraftOwner.ExecuteAsync(new ReadEditingAnnotations(page.Id, state.Graph.Revision), linked.Token);
            if (result.State is not null && !IsClosed)
                await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
            if (ActiveAnnotations is not null) return true;
            linked.Token.ThrowIfCancellationRequested();
            status = result.Error ?? "Не удалось прочитать заметки текущей страницы. Повторите загрузку.";
            return false;
        }
        finally { inspectingAnnotations = false; Changed(); }
    }
}
