using System.ComponentModel;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимое состояние размещения мышью одного подготовленного штампа на одной зафиксированной чистой полной странице изображения.</summary>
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

    /// <summary>Неизменяемые пиксели выбранного штампа без передачи владения; null после сброса или освобождения.</summary>
    public StampBitmap? Preview => draft?.Bitmap;
    /// <summary>Необрезанные края исходного изображения, переведённые в координаты страницы; представление однократно добавляет своё преобразование кадра в раскладку.</summary>
    public AnnotationRasterTransform? BitmapToPage { get; private set; }
    /// <summary>Зафиксированное преобразование источника в кадр; представление добавляет только текущие масштаб и смещение кадра в раскладке.</summary>
    public AnnotationRasterTransform? PageToFrame => view?.PageToFrame;
    /// <summary>Допустимость передачи текущей позиции в Application; не окончательное разрешение записи.</summary>
    public bool CanCapture => !closed && !captured && position is not null && page is not null &&
        position.SavedPageRotation == page.Rotation;
    /// <summary>Безопасное объяснение недоступной геометрии или неразрешённого временного поворота просмотра.</summary>
    public string Status { get; private set; } = "";
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Фиксирует один подготовленный выбор и соответствующую разрешённую страницу без начала работы и изменения изображения.</summary>
    public DocumentStampPlacementViewModel(DocumentStampPlacementDraft draft, DocumentStampPageReview page,
        PageFrame frame, ILogger<DocumentStampPlacementViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(draft); ArgumentNullException.ThrowIfNull(page); ArgumentNullException.ThrowIfNull(frame);
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        if (!draft.Baseline.HasSameRevision(page.Baseline) || page.Page <= 0 || page.Rotation is not (0 or 90 or 180 or 270) ||
            frame.StampView is not { } geometry || geometry.PageIndex != page.Page - 1 || frame.PageCount < page.Page)
            throw new ArgumentException("Stamp placement requires matching source geometry and review.");
        geometry.Validate();
        // Однократно проверяем физические размеры до разрешения движения указателя или предоставления заимствованных пикселей.
        _ = StampGeometry.BitmapToPage(geometry.Page, draft.Bitmap, new(0, 0, geometry.QuarterTurns * 90, 0));
        this.draft = draft; this.page = page; view = geometry;
        if (geometry.QuarterTurns * 90 != page.Rotation)
            Status = "Перед установкой штампа верните сохранённый поворот страницы.";
        logger.LogDebug("Stamp pointer placement opened for document {DocumentId} image {ImageId}",
            page.Baseline.Scope.DocumentId, page.Baseline.Scope.ImageId);
    }

    /// <summary>Обновляет уже декодированный временный слой по пикселям кадра с сохранением прежнего ограничения исходных углов.</summary>
    public void MovePointer(double frameX, double frameY)
    {
        if (closed || captured || draft is null || view is null) return;
        var next = StampGeometry.PlaceAtFramePoint(view, draft.Bitmap, frameX, frameY);
        if (next == position) return;
        var transform = StampGeometry.BitmapToPage(view.Page, draft.Bitmap, next);
        position = next; BitmapToPage = transform; Changed();
    }

    /// <summary>Передаёт одно неизменяемое предложение щелчка; не вставляет подпись и не помечает черновик сохранённым.</summary>
    public DocumentStampPlacementProposal Capture()
    {
        if (!CanCapture) throw new InvalidOperationException("Stamp placement is not ready.");
        var proposal = new DocumentStampPlacementProposal(draft!, page!, view!, position!);
        captured = true; Changed();
        logger.LogDebug("Stamp pointer proposal captured for document {DocumentId} image {ImageId}",
            page!.Baseline.Scope.DocumentId, page.Baseline.Scope.ImageId);
        return proposal;
    }

    /// <summary>Окончательно исключает зафиксированную страницу после смены родительского контекста; поздние события указателя становятся безвредными.</summary>
    public void Invalidate()
    {
        if (closed) return;
        Close(); Status = "Страница или состояние документа изменились. Повторите выбор штампа."; Changed();
        logger.LogDebug("Stamp pointer placement invalidated");
    }

    /// <summary>Освобождает заимствованные ссылки просмотра и проверки; ранее переданное предложение остаётся у вызывающего.</summary>
    public void Dispose()
    {
        if (closed) return;
        Close(); Changed();
    }

    private void Close() { closed = true; draft = null; page = null; view = null; position = null; BitmapToPage = null; }
    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
