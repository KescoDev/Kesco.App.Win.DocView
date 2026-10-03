using System.ComponentModel;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable mouse-placement state for one prepared stamp on one captured clean complete image page.</summary>
/// <remarks>Parent supplies an authorized same-render frame and review, serializes calls on its presentation context
/// and invalidates on page/source/viewport changes. Pointer events only update a small affine value; no DB reads,
/// worker calls, bitmap copies or timers. The view borrows the prepared pixels for a separate transient layer.
/// Capture returns an intent to Application, which must independently acquire the clean-source write reservation.
/// Unsaved physical crop/flip pages are outside this initial contract; B13 must first return an actual saved source.</remarks>
public sealed class DocumentStampPlacementViewModel : INotifyPropertyChanged, IDisposable
{
    private DocumentStampPlacementDraft? draft;
    private DocumentStampPageReview? page;
    private StampPageView? view;
    private readonly ILogger logger;
    private StampPlacement? position;
    private bool captured, closed;

    /// <summary>Immutable borrowed selected stamp pixels; null after invalidation or disposal.</summary>
    public StampBitmap? Preview => draft?.Bitmap;
    /// <summary>Unclipped original bitmap edges mapped into source-page coordinates; view composes its frame/layout map once.</summary>
    public AnnotationRasterTransform? BitmapToPage { get; private set; }
    /// <summary>Captured source-to-frame map; presentation adds only its current frame-to-layout scaling/offset.</summary>
    public AnnotationRasterTransform? PageToFrame => view?.PageToFrame;
    /// <summary>Whether this current position may be offered to Application; this is not final write permission.</summary>
    public bool CanCapture => !closed && !captured && position is not null && page is not null &&
        position.SavedPageRotation == page.Rotation;
    /// <summary>Safe explanation for unavailable geometry or an unresolved temporary viewer rotation.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Captures one prepared selection and matching authorized page without starting work or changing the image.</summary>
    public DocumentStampPlacementViewModel(DocumentStampPlacementDraft draft, DocumentStampPageReview page,
        PageFrame frame, ILogger<DocumentStampPlacementViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(draft); ArgumentNullException.ThrowIfNull(page); ArgumentNullException.ThrowIfNull(frame);
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        if (!draft.Baseline.HasSameRevision(page.Baseline) || page.Page <= 0 || page.Rotation is not (0 or 90 or 180 or 270) ||
            frame.StampView is not { } geometry || geometry.PageIndex != page.Page - 1 || frame.PageCount < page.Page)
            throw new ArgumentException("Stamp placement requires matching source geometry and review.");
        geometry.Validate();
        // Validate physical extent once before allowing pointer motion or exposing the borrowed pixels.
        _ = StampGeometry.BitmapToPage(geometry.Page, draft.Bitmap, new(0, 0, geometry.QuarterTurns * 90, 0));
        this.draft = draft; this.page = page; view = geometry;
        if (geometry.QuarterTurns * 90 != page.Rotation)
            Status = "Перед установкой штампа верните сохранённый поворот страницы.";
        logger.LogDebug("Stamp pointer placement opened for document {DocumentId} image {ImageId}",
            page.Baseline.Scope.DocumentId, page.Baseline.Scope.ImageId);
    }

    /// <summary>Updates an already decoded transient layer from frame pixels, preserving legacy source-corner clamping.</summary>
    public void MovePointer(double frameX, double frameY)
    {
        if (closed || captured || draft is null || view is null) return;
        var next = StampGeometry.PlaceAtFramePoint(view, draft.Bitmap, frameX, frameY);
        if (next == position) return;
        var transform = StampGeometry.BitmapToPage(view.Page, draft.Bitmap, next);
        position = next; BitmapToPage = transform; Changed();
    }

    /// <summary>Transfers one immutable click proposal; never inserts a signature or marks an editing draft as saved.</summary>
    public DocumentStampPlacementProposal Capture()
    {
        if (!CanCapture) throw new InvalidOperationException("Stamp placement is not ready.");
        var proposal = new DocumentStampPlacementProposal(draft!, page!, view!, position!);
        captured = true; Changed();
        logger.LogDebug("Stamp pointer proposal captured for document {DocumentId} image {ImageId}",
            page!.Baseline.Scope.DocumentId, page.Baseline.Scope.ImageId);
        return proposal;
    }

    /// <summary>Retires the captured page permanently after a parent context change; late pointer events become harmless.</summary>
    public void Invalidate()
    {
        if (closed) return;
        Close(); Status = "Страница или состояние документа изменились. Повторите выбор штампа."; Changed();
        logger.LogDebug("Stamp pointer placement invalidated");
    }

    /// <summary>Releases borrowed preview/review references; a previously transferred proposal remains caller-owned.</summary>
    public void Dispose()
    {
        if (closed) return;
        Close(); Changed();
    }

    private void Close() { closed = true; draft = null; page = null; view = null; position = null; BitmapToPage = null; }
    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
