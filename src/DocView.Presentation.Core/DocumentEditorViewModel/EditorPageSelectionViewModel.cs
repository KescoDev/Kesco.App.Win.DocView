using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable fragment-selection state for a borrowed editor, preserving native source units across viewport adapters.</summary>
/// <remarks>WPF/Avalonia removes its own DIP/zoom/scroll/letterbox mapping before calling this on the
/// serialized presentation context. One captured page/frame/revision owns no pixels and creates no tasks,
/// timers, IO or graph mutations. Source changes invalidate selection; dispatch still checks DIV-105.
/// The view owns this listener and disposes it before its editor. Pointer logs would expose needless
/// document geometry and saturate the log queue; only the existing crop command logs the business action.</remarks>
public sealed class EditorPageSelectionViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly DocumentEditorViewModel editor;
    private Capture? capture;
    private EditingPoint endpoint;
    private bool dragging, disposed;

    /// <summary>Registers one borrowed-editor listener; construction performs no metadata or pixel load.</summary>
    public EditorPageSelectionViewModel(DocumentEditorViewModel editor)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor)); editor.PropertyChanged += EditorChanged;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Whether the current captured frame is still receiving one drag; graph state is untouched.</summary>
    public bool IsSelecting => dragging && CurrentCapture is not null;

    /// <summary>Actual transient source selection, including explicit raster edge snap and fractional PDF units.</summary>
    /// <remarks>Zero-area drags produce no selection even if snapping their single point could cover a pixel.</remarks>
    public EditingRectangle? SourceSelection
    {
        get
        {
            if (CurrentCapture is not { } current) return null;
            var display = EditingRectangle.Between(current.Anchor, endpoint);
            if (display.Width <= 0 || display.Height <= 0) return null;
            var source = current.Page.Transform.SelectionToSource(display, current.Page.Crop).Intersect(current.Page.Crop);
            if (current.Page.Geometry.Space == EditingCoordinateSpace.Pixels)
            {
                double left = Math.Max(current.Page.Crop.X, Math.Floor(source.X)), top = Math.Max(current.Page.Crop.Y, Math.Floor(source.Y));
                double right = Math.Min(current.Page.Crop.Right, Math.Ceiling(source.Right)), bottom = Math.Min(current.Page.Crop.Bottom, Math.Ceiling(source.Bottom));
                source = new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
            }
            return source.IsFinite && source.Width > 0 && source.Height > 0 ? source : null;
        }
    }

    /// <summary>Overlay bounds in displayed native units, mapped from the actual snapped source rectangle.</summary>
    public EditingRectangle? DisplaySelection
    {
        get
        {
            if (CurrentCapture is not { } current || SourceSelection is not { } source) return null;
            return EditingRectangle.Between(current.Page.Transform.ToDisplay(new(source.X, source.Y), current.Page.Crop),
                current.Page.Transform.ToDisplay(new(source.Right, source.Bottom), current.Page.Crop));
        }
    }

    /// <summary>Completed stable crop parameter; delayed menu/dialog invocation cannot retarget another graph/page.</summary>
    public EditorCropIntent? CropIntent => !dragging && CurrentCapture is { } current && SourceSelection is { } bounds && current.Page.Geometry.AllowsCrop(bounds)
        ? new(current.Page.Id, current.Frame.GraphRevision, bounds) : null;
    /// <summary>Current command availability only; the Application queue remains the final revision/authority gate.</summary>
    public bool CanCrop => CropIntent is { } intent && editor.CropCommand.CanExecute(intent);

    /// <summary>Begins one native-coordinate selection only inside the current authorized displayed page.</summary>
    /// <returns>False for unavailable, nonfinite, outside or overlapping input; previous completed selection is not erased on refused input.</returns>
    public bool Begin(EditingPoint point)
    {
        if (disposed || dragging || !editor.CanEdit || editor.ActivePage is not { IsIncluded: true } page ||
            editor.CurrentRenderedPage is not { } frame || !Finite(point) || point.X < 0 || point.Y < 0 ||
            point.X > frame.Geometry.Width || point.Y > frame.Geometry.Height) return false;
        capture = new(page, frame, point); endpoint = point; dragging = true; Changed(); return true;
    }

    /// <summary>Updates one bounded transient endpoint; outside dragging extends only to the page edge, without background work.</summary>
    public bool Update(EditingPoint point)
    {
        if (!dragging || disposed) return false;
        if (!editor.CanEdit || CurrentCapture is not { } current || !Finite(point)) { Clear(); return false; }
        endpoint = new(Math.Clamp(point.X, 0, current.Frame.Geometry.Width), Math.Clamp(point.Y, 0, current.Frame.Geometry.Height));
        Changed(); return true;
    }

    /// <summary>Ends the drag and retains source selection for a later crop/note action; never applies a graph command.</summary>
    public bool End(EditingPoint point)
    {
        if (!Update(point)) return false;
        dragging = false; Changed(); return SourceSelection is not null;
    }

    /// <summary>Releases selection on Esc/cancel or unexpected capture loss during a drag; normal release after End retains the selection.</summary>
    /// <remarks>No undo, file or dirty state is altered. The viewport adapter distinguishes its normal release
    /// from unexpected capture loss and calls this only for the latter while IsSelecting is true.</remarks>
    public void Clear()
    {
        if (capture is null && !dragging) return;
        capture = null; endpoint = default; dragging = false; Changed();
    }

    /// <summary>Checks source lifetime/publication rather than accepting a frame whose GUI notification has not yet arrived.</summary>
    private Capture? CurrentCapture => !disposed && !editor.IsClosed && capture is { } current &&
        editor.ActivePage?.Id == current.Page.Id && ReferenceEquals(editor.CurrentRenderedPage, current.Frame) ? current : null;

    /// <summary>Observes editor invalidation without feeding changes back into the editor or creating a reload loop.</summary>
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    { if (capture is not null && (CurrentCapture is null || dragging && !editor.CanEdit)) Clear(); }

    private static bool Finite(EditingPoint point) => double.IsFinite(point.X) && double.IsFinite(point.Y);
    private void Changed() => PropertyChanged?.Invoke(this, new(null));

    /// <summary>Detaches only this model's listener/capture; borrowed editor and rendered pixel owner keep their own lifetime.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true; editor.PropertyChanged -= EditorChanged; Clear();
    }

    /// <summary>One immutable source context plus a borrowed bounded display-frame identity; no source or pixel ownership transfers.</summary>
    private sealed record Capture(EditingPage Page, EditingRenderedPage Frame, EditingPoint Anchor);
}
