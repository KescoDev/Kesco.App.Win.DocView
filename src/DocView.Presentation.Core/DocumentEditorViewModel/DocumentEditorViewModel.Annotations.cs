using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Captured dialog draft; later UI confirmation cannot substitute a newer page/revision silently.</summary>
public sealed record EditorAnnotationIntent(Guid Page, long Revision, EditingAnnotation Mark);
/// <summary>Captured native-space move/resize, separate from confirmation of a style/author change.</summary>
public sealed record EditorAnnotationMove(Guid Page, long Revision, Guid Mark, EditingRectangle Bounds);

/// <summary>Portable annotation commands and window-local selection/filter state; native decoding and authority stay behind Application.</summary>
public sealed partial class DocumentEditorViewModel
{
    /// <summary>Reads a complete document-wide catalog through the shared owner's serialized, authorized queue.</summary>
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

    /// <summary>Current-authorized loaded metadata, or null when uninspected/stale/revoked/closed; private draft ownership remains intact.</summary>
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
    /// <summary>Window-local filter, unrelated to persisted Keep/Burn/Remove or current permissions.</summary>
    public EditingAnnotationView AnnotationView => annotationView;
    /// <summary>Window-local invalidation identity even when a newly supplied filter is value-equal to the previous one.</summary>
    internal long AnnotationViewRevision => annotationViewRevision;
    /// <summary>Lazy metadata projection of visible layers; the View owns virtualization and eventual bounded appearance rendering.</summary>
    public IEnumerable<EditingAnnotation> VisibleAnnotations => EditingAnnotationOrder.BackToFront(
        ActiveAnnotations?.Marks ?? ImmutableArray<EditingAnnotation>.Empty).Where(annotationView.Includes);
    /// <summary>Selected visible retained mark; a hidden/deleted/other-page ID never becomes an edit capability.</summary>
    public EditingAnnotation? SelectedAnnotation => selectedAnnotation is { } id ?
        ActiveAnnotations?.Marks.FirstOrDefault(mark => mark.Id == id && annotationView.Includes(mark)) : null;
    /// <summary>Loads only the active included page's annotations through the observed owner queue.</summary>
    public AsyncUiCommand InspectAnnotationsCommand { get; private set; } = null!;
    /// <summary>Commits one captured marker/frame/text/note dialog, assigning the authenticated author in Application.</summary>
    public AsyncUiCommand AddAnnotationCommand { get; private set; } = null!;
    /// <summary>Commits one captured complete style dialog, including thickness/text/font in shared undo.</summary>
    public AsyncUiCommand EditAnnotationCommand { get; private set; } = null!;
    /// <summary>Applies one captured source-space move/resize without changing the old group label.</summary>
    public AsyncUiCommand MoveAnnotationCommand { get; private set; } = null!;
    /// <summary>Explicitly removes the selected visible known layer as one reversible user action.</summary>
    public AsyncUiCommand RemoveAnnotationCommand { get; private set; } = null!;
    /// <summary>Changes selected included pages' annotation output, without consulting view filters.</summary>
    public AsyncUiCommand AnnotationOutputCommand { get; private set; } = null!;
    /// <summary>Changes selected included pages' stamp Burn/Remove output intent; no DB stamp is fabricated.</summary>
    public AsyncUiCommand StampOutputCommand { get; private set; } = null!;

    /// <summary>Wires portable typed commands into the same command ownership, error observation and shutdown as page editing.</summary>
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

    /// <summary>Captures a new dialog draft in original native units; Cancel leaves this private value uncommitted.</summary>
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
    /// <summary>Captures the exact selected mark/revision for a style dialog; no source/shared state changes yet.</summary>
    public EditorAnnotationIntent CaptureSelectedAnnotation()
    {
        if (!CanEdit || ActivePage is not { IsIncluded: true } page || SelectedAnnotation is not { CanEdit: true } mark || State is null)
            throw new InvalidOperationException("Selected annotation is not editable.");
        return new(page.Id, State.Graph.Revision, mark);
    }
    /// <summary>Changes only this view's selected layer; uninspected/hidden/removed IDs leave the previous selection intact.</summary>
    public void SelectAnnotation(Guid? id)
    {
        if (IsClosed || resolving) return;
        if (id is { } selected && !VisibleAnnotations.Any(mark => mark.Id == selected))
            throw new ArgumentException("Annotation is not visible in this page.", nameof(id));
        selectedAnnotation = id; Changed();
    }
    /// <summary>Changes only this view's filter with bounded ordinal groups; hidden layers survive undo/output intact.</summary>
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
    /// <summary>Applies a detached group's local view choice only if its original scope survived actual child closure.</summary>
    public bool TryApplyAnnotationView(EditorAnnotationViewIntent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (!IsRevisionCurrent(intent.Revision) || ActivePage?.Id != intent.Page) return false;
        SetAnnotationView(intent.View); return true;
    }
    /// <summary>A captured dialog may operate only on its current inspected included page/revision.</summary>
    internal bool IsCurrentAnnotationIntent(Guid page, long revision) => IsCurrentPageIntent(page, revision) && ActiveAnnotations is not null;

    /// <summary>Checks projected and immediate owner publication before passive viewport requests, without granting mutation authority.</summary>
    internal bool IsCurrentPageIntent(Guid page, long revision)
    {
        if (IsClosed || resolving || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
            ActivePage is not { IsIncluded: true } active || active.Id != page ||
            State is not { Availability: DocumentEditingAvailability.Available } state || state.Graph.Revision != revision) return false;
        var current = view.Subscription.Current;
        return !current.IsClosed && current.State.Availability == DocumentEditingAvailability.Available && current.State.Graph.Revision == revision;
    }

    /// <summary>One coordinator-owned lazy inspection before its active frame; cancellable through the same authorized owner queue.</summary>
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
