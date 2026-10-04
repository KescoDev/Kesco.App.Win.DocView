using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>One source or displayed rectangle edge; None denotes whole-note movement rather than a corner resize.</summary>
public enum EditorAnnotationBorder
{
    /// <summary>Whole-note movement; no single edge is resized.</summary>
    None,
    /// <summary>The left edge in the explicitly named source/display coordinate space.</summary>
    Left,
    /// <summary>The right edge in the explicitly named source/display coordinate space.</summary>
    Right,
    /// <summary>The top edge in the explicitly named source/display coordinate space.</summary>
    Top,
    /// <summary>The bottom edge in the explicitly named source/display coordinate space.</summary>
    Bottom
}

/// <summary>Visible source hit and transformed cursor edge; readonly metadata never grants permission to move.</summary>
public sealed record EditorAnnotationHit(Guid Annotation, EditorAnnotationBorder SourceBorder,
    EditorAnnotationBorder DisplayBorder, bool CanMove);

/// <summary>Portable note selection and transient move/resize, committing no graph state during pointer motion.</summary>
/// <remarks>Owned by the editor View on its serialized presentation context. WPF/Avalonia first removes
/// DIP/zoom/scroll into displayed native page units. Borrows the editor/current frame and immutable metadata,
/// owns only a listener, bounded hit projection and one capture; no native pixels, tasks, timers or IO.
/// End returns a captured command parameter for the View's observed dispatch through Application. DIV-108
/// preserves source edge/order/bounds rules while eliminating incremental shared mutation and stale gestures.</remarks>
public sealed class EditorAnnotationInteractionViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly DocumentEditorViewModel editor;
    private HitProjection? projection;
    private Capture? capture;
    private EditingRectangle candidate;
    private bool dragging, disposed;

    /// <summary>Registers one borrowed editor listener; construction performs no inspection or rendering.</summary>
    public EditorAnnotationInteractionViewModel(DocumentEditorViewModel editor)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor)); editor.PropertyChanged += EditorChanged;
    }
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Whether one current source/frame capture is receiving pointer motion.</summary>
    public bool IsDragging => dragging && CurrentCapture is not null;
    /// <summary>Temporary original-unit outline; this is not a shared annotation edit or saved content.</summary>
    public EditingRectangle? SourceBounds => CurrentCapture is null ? null : candidate;
    /// <summary>Temporary outline transformed once for the View, which clips it to its viewport.</summary>
    public EditingRectangle? DisplayBounds => CurrentCapture is { } current ? Display(current.Projection.Page, candidate) : null;
    /// <summary>Current transformed edge for a framework-specific cursor; None denotes whole-note movement.</summary>
    public EditorAnnotationBorder DisplayBorder => CurrentCapture is { } current ?
        DisplayedBorder(current.Projection.Page, current.Mark.Bounds!.Value, current.Border) : EditorAnnotationBorder.None;
    /// <summary>Completed meaningful action bound to the exact page/frame revision; never automatically dispatched.</summary>
    public EditorAnnotationMove? MoveIntent => !dragging && CurrentCapture is { } current && candidate != current.Mark.Bounds!.Value
        ? new(current.Projection.Page.Id, current.Projection.Frame.GraphRevision, current.Mark.Id, candidate) : null;
    /// <summary>Current command availability only; final current revision/authority checks occur in the owner queue.</summary>
    public bool CanCommit => MoveIntent is { } intent && editor.MoveAnnotationCommand.CanExecute(intent);

    /// <summary>Hits the foremost visible known rectangle without resorting layers on each pointer event.</summary>
    /// <remarks>Half-open source edges match legacy Rectangle.Contains; opaque geometry is never inferred.
    /// A source with no supported pixel grid can still be selected, but has no faithful drag tolerance.</remarks>
    public EditorAnnotationHit? HitTest(EditingPoint point)
    {
        if (Projection() is not { } current || !Inside(point, current.Frame.Geometry)) return null;
        var source = current.Page.Transform.ToSource(point, current.Page.Crop);
        foreach (var mark in current.FrontToBack)
            if (mark.Bounds is { } bounds && source.X >= bounds.X && source.Y >= bounds.Y && source.X < bounds.Right && source.Y < bounds.Bottom)
            {
                bool movable = editor.CanEdit && mark.CanEdit && current.Scale is not null && current.Page.Geometry.AllowsCrop(bounds);
                var border = movable ? NearestBorder(source, bounds, current.Scale!.Value) : EditorAnnotationBorder.None;
                return new(mark.Id, border, DisplayedBorder(current.Page, bounds, border), movable);
            }
        return null;
    }

    /// <summary>Selects a hit note and begins an editable capture; readonly hits remain selected without enabling movement.</summary>
    public bool Begin(EditingPoint point)
    {
        if (disposed || dragging || !editor.CanEdit || HitTest(point) is not { } hit || Projection() is not { } current) return false;
        Clear(); editor.SelectAnnotation(hit.Annotation);
        if (!hit.CanMove || !ReferenceEquals(current, Projection())) return false;
        var mark = editor.SelectedAnnotation;
        if (mark?.Bounds is not { } bounds || mark.Id != hit.Annotation) return false;
        capture = new(current, mark, current.Page.Transform.ToSource(point, current.Page.Crop), hit.SourceBorder);
        candidate = bounds; dragging = true; Changed(); return true;
    }

    /// <summary>Updates only one outline from the initial anchor; outside pointers are bounded by full original source edges.</summary>
    public bool Update(EditingPoint point)
    {
        if (disposed || !dragging) return false;
        if (!editor.CanEdit || CurrentCapture is not { } current || !Finite(point)) { Clear(); return false; }
        var page = current.Projection.Page; var original = current.Mark.Bounds!.Value;
        var source = page.Transform.ToSource(point, page.Crop);
        double dx = source.X - current.Anchor.X, dy = source.Y - current.Anchor.Y;
        if (!double.IsFinite(dx) || !double.IsFinite(dy)) { Clear(); return false; }
        if (page.Geometry.Space == EditingCoordinateSpace.Pixels)
        { dx = Math.Round(dx, MidpointRounding.AwayFromZero); dy = Math.Round(dy, MidpointRounding.AwayFromZero); }
        var scale = current.Projection.Scale!.Value;
        double minimumX = Math.Min(original.Width, 1 / scale.X), minimumY = Math.Min(original.Height, 1 / scale.Y);
        var next = current.Border switch
        {
            EditorAnnotationBorder.Left => Edges(Math.Clamp(original.X + dx, 0, original.Right - minimumX), original.Y, original.Right, original.Bottom),
            EditorAnnotationBorder.Right => Edges(original.X, original.Y, Math.Clamp(original.Right + dx, original.X + minimumX, page.Geometry.Width), original.Bottom),
            EditorAnnotationBorder.Top => Edges(original.X, Math.Clamp(original.Y + dy, 0, original.Bottom - minimumY), original.Right, original.Bottom),
            EditorAnnotationBorder.Bottom => Edges(original.X, original.Y, original.Right, Math.Clamp(original.Bottom + dy, original.Y + minimumY, page.Geometry.Height)),
            _ => new EditingRectangle(Math.Clamp(original.X + dx, 0, page.Geometry.Width - original.Width),
                Math.Clamp(original.Y + dy, 0, page.Geometry.Height - original.Height), original.Width, original.Height)
        };
        // Native floating edges are validated without inventing a persisted epsilon or clipping a future Domain request.
        if (!page.Geometry.AllowsCrop(next)) return false;
        candidate = next; Changed(); return true;
    }

    /// <summary>Ends one gesture and retains its meaningful revision-bound intent; click/no-op creates no action/history.</summary>
    public EditorAnnotationMove? End(EditingPoint point)
    {
        if (!Update(point)) { Clear(); return null; }
        dragging = false; Changed(); return MoveIntent;
    }
    /// <summary>Cancels on Esc/unexpected mouse-capture loss; normal release after End must preserve the completed intent.</summary>
    public void Clear()
    {
        if (capture is null && !dragging) return;
        capture = null; candidate = default; dragging = false; Changed();
    }

    /// <summary>Rebuilds metadata order only when its current authority/frame/inspection/filter identity changes.</summary>
    private HitProjection? Projection()
    {
        if (disposed || editor.ActivePage is not { IsIncluded: true } page || editor.CurrentRenderedPage is not { } frame ||
            editor.ActiveAnnotations is not { } annotations) { projection = null; return null; }
        if (projection is { } existing && ReferenceEquals(existing.Page, page) && ReferenceEquals(existing.Frame, frame) &&
            ReferenceEquals(existing.Annotations, annotations) && ReferenceEquals(existing.Filter, editor.AnnotationView)) return existing;
        PixelScale? scale = null;
        if (page.Geometry.Space == EditingCoordinateSpace.Pixels) scale = new(1, 1);
        else
        {
            try
            {
                var grid = StampGeometry.PdfPageSpace(page.Geometry.Width, page.Geometry.Height);
                scale = new(grid.Width / page.Geometry.Width, grid.Height / page.Geometry.Height);
            }
            catch (NotSupportedException) { /* No guessed grid for an otherwise viewable native PDF. */ }
        }
        var layers = EditingAnnotationOrder.BackToFront(annotations.Marks).Where(editor.AnnotationView.Includes)
            .Where(mark => mark.Bounds is { IsFinite: true, Width: > 0, Height: > 0 }).Reverse().ToImmutableArray();
        return projection = new(page, frame, annotations, editor.AnnotationView, layers, scale);
    }
    /// <summary>Rejects late view notifications as well as explicit selection/frame/filter changes.</summary>
    private Capture? CurrentCapture => !disposed && capture is { } current && ReferenceEquals(current.Projection, Projection()) &&
        editor.SelectedAnnotation?.Id == current.Mark.Id ? current : null;
    /// <summary>Cancels stale captures without feeding pointer updates back into shared editor state.</summary>
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    { if (capture is not null && (CurrentCapture is null || dragging && !editor.CanEdit)) Clear(); }

    /// <summary>Preserves legacy closest-edge tie precedence in source pixels, independent of viewport zoom.</summary>
    private static EditorAnnotationBorder NearestBorder(EditingPoint source, EditingRectangle bounds, PixelScale scale)
    {
        double tolerance = Math.Max(10, Math.Min(bounds.Width * scale.X, bounds.Height * scale.Y) / 100);
        double left = (source.X - bounds.X) * scale.X, right = (bounds.Right - source.X) * scale.X;
        double top = (source.Y - bounds.Y) * scale.Y, bottom = (bounds.Bottom - source.Y) * scale.Y;
        if (left <= tolerance && left < right && left < top && left < bottom) return EditorAnnotationBorder.Left;
        if (right <= tolerance && right < top && right < bottom) return EditorAnnotationBorder.Right;
        if (top <= tolerance && top < bottom) return EditorAnnotationBorder.Top;
        return bottom <= tolerance ? EditorAnnotationBorder.Bottom : EditorAnnotationBorder.None;
    }
    /// <summary>Maps an edge midpoint through the captured D4 transform for portable cursor orientation.</summary>
    private static EditorAnnotationBorder DisplayedBorder(EditingPage page, EditingRectangle bounds, EditorAnnotationBorder border)
    {
        if (border == EditorAnnotationBorder.None) return border;
        var center = new EditingPoint(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        var edge = border switch
        {
            EditorAnnotationBorder.Left => center with { X = bounds.X },
            EditorAnnotationBorder.Right => center with { X = bounds.Right },
            EditorAnnotationBorder.Top => center with { Y = bounds.Y },
            _ => center with { Y = bounds.Bottom }
        };
        var displayedCenter = page.Transform.ToDisplay(center, page.Crop); var displayedEdge = page.Transform.ToDisplay(edge, page.Crop);
        if (displayedEdge.X < displayedCenter.X) return EditorAnnotationBorder.Left;
        if (displayedEdge.X > displayedCenter.X) return EditorAnnotationBorder.Right;
        return displayedEdge.Y < displayedCenter.Y ? EditorAnnotationBorder.Top : EditorAnnotationBorder.Bottom;
    }
    private static EditingRectangle Display(EditingPage page, EditingRectangle bounds) => EditingRectangle.Between(
        page.Transform.ToDisplay(new(bounds.X, bounds.Y), page.Crop), page.Transform.ToDisplay(new(bounds.Right, bounds.Bottom), page.Crop));
    private static EditingRectangle Edges(double left, double top, double right, double bottom) => new(left, top, right - left, bottom - top);
    private static bool Finite(EditingPoint point) => double.IsFinite(point.X) && double.IsFinite(point.Y);
    private static bool Inside(EditingPoint point, EditingPageGeometry geometry) => Finite(point) &&
        point.X >= 0 && point.Y >= 0 && point.X <= geometry.Width && point.Y <= geometry.Height;
    private void Changed() => PropertyChanged?.Invoke(this, new(null));

    /// <summary>Detaches this listener and frees metadata/capture references; borrowed editor/frame resources retain their owners.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true; editor.PropertyChanged -= EditorChanged; projection = null; Clear();
    }
    /// <summary>Metadata-only source units to legacy hit-test pixel grid; no decoded buffer or physical-DPI inference.</summary>
    private readonly record struct PixelScale(double X, double Y);
    /// <summary>Bounded sorted metadata snapshot; borrows current frame solely for publication/revision validation.</summary>
    private sealed record HitProjection(EditingPage Page, EditingRenderedPage Frame, EditingPageAnnotations Annotations,
        EditingAnnotationView Filter, ImmutableArray<EditingAnnotation> FrontToBack, PixelScale? Scale);
    /// <summary>One original immutable mark/anchor context; candidate geometry is transient and separately retained.</summary>
    private sealed record Capture(HitProjection Projection, EditingAnnotation Mark, EditingPoint Anchor, EditorAnnotationBorder Border);
}
