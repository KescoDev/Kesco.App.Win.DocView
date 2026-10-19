using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимое от среды состояние выбора фрагмента заимствованного редактора с сохранением исходных единиц между адаптерами области просмотра.</summary>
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

    /// <summary>Регистрирует один обработчик заимствованного редактора; создание не загружает метаданные и пиксели.</summary>
    public EditorPageSelectionViewModel(DocumentEditorViewModel editor)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor)); editor.PropertyChanged += EditorChanged;
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Продолжается ли одно перетаскивание текущего зафиксированного кадра; состояние графа не меняется.</summary>
    public bool IsSelecting => dragging && CurrentCapture is not null;

    /// <summary>Фактический временный выбор источника, включая явную привязку к растровым границам и дробные единицы PDF.</summary>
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

    /// <summary>Границы наложения в отображаемых исходных единицах, полученные из фактически привязанного исходного прямоугольника.</summary>
    public EditingRectangle? DisplaySelection
    {
        get
        {
            if (CurrentCapture is not { } current || SourceSelection is not { } source) return null;
            return EditingRectangle.Between(current.Page.Transform.ToDisplay(new(source.X, source.Y), current.Page.Crop),
                current.Page.Transform.ToDisplay(new(source.Right, source.Bottom), current.Page.Crop));
        }
    }

    /// <summary>Завершённый постоянный параметр обрезки; отложенный вызов меню или диалога не может выбрать другой граф или страницу.</summary>
    public EditorCropIntent? CropIntent => !dragging && CurrentCapture is { } current && SourceSelection is { } bounds && current.Page.Geometry.AllowsCrop(bounds)
        ? new(current.Page.Id, current.Frame.GraphRevision, bounds) : null;
    /// <summary>Только текущая доступность команды; очередь Application остаётся окончательной проверкой версии и полномочий.</summary>
    public bool CanCrop => CropIntent is { } intent && editor.CropCommand.CanExecute(intent);

    /// <summary>Начинает один выбор в исходных координатах только внутри текущей разрешённой отображаемой страницы.</summary>
    /// <returns>False for unavailable, nonfinite, outside or overlapping input; previous completed selection is not erased on refused input.</returns>
    public bool Begin(EditingPoint point)
    {
        if (disposed || dragging || !editor.CanEdit || editor.ActivePage is not { IsIncluded: true } page ||
            editor.CurrentRenderedPage is not { } frame || !Finite(point) || point.X < 0 || point.Y < 0 ||
            point.X > frame.Geometry.Width || point.Y > frame.Geometry.Height) return false;
        capture = new(page, frame, point); endpoint = point; dragging = true; Changed(); return true;
    }

    /// <summary>Обновляет одну ограниченную временную конечную точку; перетаскивание снаружи доходит только до края страницы без фоновой работы.</summary>
    public bool Update(EditingPoint point)
    {
        if (!dragging || disposed) return false;
        if (!editor.CanEdit || CurrentCapture is not { } current || !Finite(point)) { Clear(); return false; }
        endpoint = new(Math.Clamp(point.X, 0, current.Frame.Geometry.Width), Math.Clamp(point.Y, 0, current.Frame.Geometry.Height));
        Changed(); return true;
    }

    /// <summary>Завершает перетаскивание и сохраняет исходный выбор для последующей обрезки или заметки; не применяет команду графа.</summary>
    public bool End(EditingPoint point)
    {
        if (!Update(point)) return false;
        dragging = false; Changed(); return SourceSelection is not null;
    }

    /// <summary>Освобождает выбор по Esc, отмене или неожиданной потере захвата при перетаскивании; штатное освобождение после End сохраняет выбор.</summary>
    /// <remarks>No undo, file or dirty state is altered. The viewport adapter distinguishes its normal release
    /// from unexpected capture loss and calls this only for the latter while IsSelecting is true.</remarks>
    public void Clear()
    {
        if (capture is null && !dragging) return;
        capture = null; endpoint = default; dragging = false; Changed();
    }

    /// <summary>Проверяет время жизни и публикацию источника, не принимая кадр, уведомление интерфейса о котором ещё не поступило.</summary>
    private Capture? CurrentCapture => !disposed && !editor.IsClosed && capture is { } current &&
        editor.ActivePage?.Id == current.Page.Id && ReferenceEquals(editor.CurrentRenderedPage, current.Frame) ? current : null;

    /// <summary>Наблюдает сброс редактора без обратной передачи изменений и создания цикла перезагрузки.</summary>
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    { if (capture is not null && (CurrentCapture is null || dragging && !editor.CanEdit)) Clear(); }

    private static bool Finite(EditingPoint point) => double.IsFinite(point.X) && double.IsFinite(point.Y);
    private void Changed() => PropertyChanged?.Invoke(this, new(null));

    /// <summary>Отсоединяет только обработчик и захват этой модели; заимствованный редактор и владелец отрисованных пикселей сохраняют своё время жизни.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true; editor.PropertyChanged -= EditorChanged; Clear();
    }

    /// <summary>Один неизменяемый контекст источника и заимствованный идентификатор ограниченного кадра отображения; владение источником и пикселями не передаётся.</summary>
    private sealed record Capture(EditingPage Page, EditingRenderedPage Frame, EditingPoint Anchor);
}
