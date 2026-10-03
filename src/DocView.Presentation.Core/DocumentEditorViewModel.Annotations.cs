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
    private Guid? selectedAnnotation;
    private EditingAnnotationView annotationView = new();

    /// <summary>Current-authorized loaded metadata, or null when uninspected/stale/revoked/closed; private draft ownership remains intact.</summary>
    public EditingPageAnnotations? ActiveAnnotations
    {
        get
        {
            if (IsClosed || lifetime.IsCancellationRequested || view.Owner.Lifetime.IsCancellationRequested ||
                ActivePage is not { } page || State is not { Availability: DocumentEditingAvailability.Available } state) return null;
            var current = view.Subscription.Current;
            if (current.IsClosed || current.State.Availability != DocumentEditingAvailability.Available || current.State.Graph.Revision != state.Graph.Revision)
                return null;
            return state.Graph.Annotations?.GetValueOrDefault(page.Id);
        }
    }
    /// <summary>Window-local filter, unrelated to persisted Keep/Burn/Remove or current permissions.</summary>
    public EditingAnnotationView AnnotationView => annotationView;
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
        if (!Enum.IsDefined(value.Mode) || value.CurrentGroup?.Length > DocumentEditingState.MaximumAnnotationLabelCharacters ||
            value.Groups?.Count > DocumentEditingState.MaximumAnnotationsPerPage ||
            value.Groups?.Any(group => group is null || group.Length > DocumentEditingState.MaximumAnnotationLabelCharacters) == true)
            throw new ArgumentException("Invalid annotation view.", nameof(value));
        if (IsClosed || resolving) return;
        annotationView = value with { Groups = value.Groups?.WithComparer(StringComparer.Ordinal) };
        if (SelectedAnnotation is null) selectedAnnotation = null;
        Changed();
    }
    /// <summary>A captured dialog may operate only on its current inspected included page/revision.</summary>
    private bool IsCurrentAnnotationIntent(Guid page, long revision) => ActivePage is { IsIncluded: true } active && active.Id == page &&
        State?.Graph.Revision == revision && ActiveAnnotations is not null;
}
