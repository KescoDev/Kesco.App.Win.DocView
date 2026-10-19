using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Одна сторона исходного или отображаемого прямоугольника; None обозначает перемещение всей заметки, а не изменение угла.</summary>
public enum EditorAnnotationBorder
{
    /// <summary>Перемещение всей заметки без изменения отдельной стороны.</summary>
    None,
    /// <summary>Левая сторона в явно указанной системе исходных или экранных координат.</summary>
    Left,
    /// <summary>Правая сторона в явно указанной системе исходных или экранных координат.</summary>
    Right,
    /// <summary>Верхняя сторона в явно указанной системе исходных или экранных координат.</summary>
    Top,
    /// <summary>Нижняя сторона в явно указанной системе исходных или экранных координат.</summary>
    Bottom
}

/// <summary>Видимое попадание в исходную область и преобразованная сторона для курсора; метаданные только для чтения не дают права перемещения.</summary>
public sealed record EditorAnnotationHit(Guid Annotation, EditorAnnotationBorder SourceBorder,
    EditorAnnotationBorder DisplayBorder, bool CanMove);

/// <summary>Независимый от среды выбор заметки и временное перемещение или изменение размера без записи состояния графа при движении указателя.</summary>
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

    /// <summary>Регистрирует один заимствованный обработчик редактора; создание не запускает исследование и отрисовку.</summary>
    public EditorAnnotationInteractionViewModel(DocumentEditorViewModel editor)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor)); editor.PropertyChanged += EditorChanged;
    }
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Получает ли текущий снимок источника и кадра перемещения указателя.</summary>
    public bool IsDragging => dragging && CurrentCapture is not null;
    /// <summary>Временный контур в исходных единицах; не является общей правкой аннотации или сохранённым содержимым.</summary>
    public EditingRectangle? SourceBounds => CurrentCapture is null ? null : candidate;
    /// <summary>Временный контур, один раз преобразованный для представления, которое обрезает его по области просмотра.</summary>
    public EditingRectangle? DisplayBounds => CurrentCapture is { } current ? Display(current.Projection.Page, candidate) : null;
    /// <summary>Текущая преобразованная сторона для курсора конкретной среды; None обозначает перемещение всей заметки.</summary>
    public EditorAnnotationBorder DisplayBorder => CurrentCapture is { } current ?
        DisplayedBorder(current.Projection.Page, current.Mark.Bounds!.Value, current.Border) : EditorAnnotationBorder.None;
    /// <summary>Завершённое значимое действие для точной версии страницы и кадра; автоматически не отправляется.</summary>
    public EditorAnnotationMove? MoveIntent => !dragging && CurrentCapture is { } current && candidate != current.Mark.Bounds!.Value
        ? new(current.Projection.Page.Id, current.Projection.Frame.GraphRevision, current.Mark.Id, candidate) : null;
    /// <summary>Только текущая доступность команды; окончательная проверка версии и полномочий выполняется в очереди владельца.</summary>
    public bool CanCommit => MoveIntent is { } intent && editor.MoveAnnotationCommand.CanExecute(intent);

    /// <summary>Находит верхний видимый известный прямоугольник без пересортировки слоёв при каждом событии указателя.</summary>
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

    /// <summary>Выбирает заметку под указателем и начинает редактируемый снимок; попадание в объект только для чтения оставляет выбор без разрешения перемещения.</summary>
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

    /// <summary>Обновляет один контур от начальной опоры; указатель снаружи ограничивается полными исходными границами.</summary>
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
        // Исходные вещественные границы проверяются без вымышленного сохраняемого допуска и обрезки будущего запроса Domain.
        if (!page.Geometry.AllowsCrop(next)) return false;
        candidate = next; Changed(); return true;
    }

    /// <summary>Завершает жест и сохраняет значимое намерение, связанное с версией; щелчок без изменения не создаёт действие и историю.</summary>
    public EditorAnnotationMove? End(EditingPoint point)
    {
        if (!Update(point)) { Clear(); return null; }
        dragging = false; Changed(); return MoveIntent;
    }
    /// <summary>Отменяет по Esc и неожиданной потере захвата мыши; штатное освобождение после End сохраняет завершённое намерение.</summary>
    public void Clear()
    {
        if (capture is null && !dragging) return;
        capture = null; candidate = default; dragging = false; Changed();
    }

    /// <summary>Перестраивает порядок метаданных только при изменении текущих полномочий, кадра, исследования или фильтра.</summary>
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
            catch (NotSupportedException) { /* Не угадываем сетку для PDF, который и без того можно просмотреть собственными средствами. */ }
        }
        var layers = EditingAnnotationOrder.BackToFront(annotations.Marks).Where(editor.AnnotationView.Includes)
            .Where(mark => mark.Bounds is { IsFinite: true, Width: > 0, Height: > 0 }).Reverse().ToImmutableArray();
        return projection = new(page, frame, annotations, editor.AnnotationView, layers, scale);
    }
    /// <summary>Отклоняет поздние уведомления представления и явные изменения выбора, кадра и фильтра.</summary>
    private Capture? CurrentCapture => !disposed && capture is { } current && ReferenceEquals(current.Projection, Projection()) &&
        editor.SelectedAnnotation?.Id == current.Mark.Id ? current : null;
    /// <summary>Отменяет устаревшие снимки без обратной передачи движений указателя в общее состояние редактора.</summary>
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    { if (capture is not null && (CurrentCapture is null || dragging && !editor.CanEdit)) Clear(); }

    /// <summary>Сохраняет порядок предпочтения ближайших сторон исходной системы в исходных пикселях независимо от масштаба просмотра.</summary>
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
    /// <summary>Преобразует середину стороны по зафиксированному преобразованию D4 для независимого от среды направления курсора.</summary>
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

    /// <summary>Отсоединяет обработчик и освобождает ссылки метаданных и снимка; заимствованные ресурсы редактора и кадра сохраняют владельцев.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true; editor.PropertyChanged -= EditorChanged; projection = null; Clear();
    }
    /// <summary>Переводит единицы метаданных источника в пиксельную сетку проверки попадания исходной системы; не использует декодированный буфер и оценку физического DPI.</summary>
    private readonly record struct PixelScale(double X, double Y);
    /// <summary>Ограниченный упорядоченный снимок метаданных; заимствует текущий кадр только для проверки публикации и версии.</summary>
    private sealed record HitProjection(EditingPage Page, EditingRenderedPage Frame, EditingPageAnnotations Annotations,
        EditingAnnotationView Filter, ImmutableArray<EditingAnnotation> FrontToBack, PixelScale? Scale);
    /// <summary>Один исходный неизменяемый контекст пометки и опоры; предполагаемая геометрия временна и хранится отдельно.</summary>
    private sealed record Capture(HitProjection Projection, EditingAnnotation Mark, EditingPoint Anchor, EditorAnnotationBorder Border);
}
