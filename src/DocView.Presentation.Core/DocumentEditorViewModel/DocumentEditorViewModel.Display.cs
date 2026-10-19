using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Локальное для окна состояние масштаба и прокрутки страниц; не хранит пиксели и не меняет содержимое или историю.</summary>
public sealed partial class DocumentEditorViewModel
{
    private readonly Dictionary<Guid, DisplayState> pageDisplays = [];
    private EditorViewportMetrics? displayMetrics;
    private DisplayState displayState = new(EditorDisplayMode.FitWidth, 1, 0, 0);
    /// <summary>Исходный начальный режим по ширине либо запомненный выбор страницы.</summary>
    public EditorDisplayMode DisplayMode => displayState.Mode;
    /// <summary>Явный процентный масштаб; режимы вписывания вычисляют текущий масштаб по области просмотра и метаданным источника.</summary>
    public double DisplayScale => displayState.Scale;
    /// <summary>Записанное логическое смещение прокрутки; представление может ограничить фактическое смещение своей областью при изменении размера.</summary>
    public double DisplayScrollX => displayState.X;
    /// <summary>Записанное вертикальное логическое смещение без собственного пиксельного кэша и изменения Domain.</summary>
    public double DisplayScrollY => displayState.Y;
    /// <summary>Чистая компоновка с действующим доступом либо null до измерения или доступности; метод получения не декодирует изображение.</summary>
    public EditorDisplayLayout? DisplayLayout
    {
        get
        {
            if (displayMetrics is not { } metrics || ActivePage is not { IsIncluded: true } page ||
                State is not { } state || !IsCurrentPageIntent(page.Id, state.Graph.Revision)) return null;
            try { return EditorDisplayGeometry.For(page, DisplayMode, DisplayScale, metrics); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException) { return null; }
        }
    }
    /// <summary>Безопасный отказ компоновки; представление предлагает другой режим вписывания без раскрытия текста исключения платформы или собственного кода.</summary>
    public string DisplayError => displayMetrics is not null && ActivePage is { IsIncluded: true } page && State is { } state &&
        IsCurrentPageIntent(page.Id, state.Graph.Revision) && DisplayLayout is null
        ? "Не удалось рассчитать масштаб страницы. Выберите другой режим отображения." : "";
    /// <summary>Физический размер требует независимой плотности источника и измеренной плотности монитора; логический DPI их не заменяет.</summary>
    public bool CanDisplayPhysicalSize => ActivePage is { Geometry.DpiX: not null, Geometry.DpiY: not null } &&
        displayMetrics is { PhysicalPixelsPerInchX: not null, PhysicalPixelsPerInchY: not null };
    /// <summary>Наблюдаемый выбор режима с параметром EditorDisplayMode; недоступный физический режим остаётся отключённым.</summary>
    public AsyncUiCommand DisplayModeCommand { get; private set; } = null!;
    /// <summary>Наблюдаемый явный выбор произвольного масштаба с коэффициентом double в безопасных пределах исходной системы.</summary>
    public AsyncUiCommand DisplayScaleCommand { get; private set; } = null!;
    /// <summary>Исходный шаг увеличения 1.1 с центром в текущей видимой области страницы.</summary>
    public AsyncUiCommand ZoomInCommand { get; private set; } = null!;
    /// <summary>Исходный шаг уменьшения /1.1 с безопасной нижней границей и центрированием без изменения геометрии документа.</summary>
    public AsyncUiCommand ZoomOutCommand { get; private set; } = null!;
    /// <summary>Исходный FitToSelection с зафиксированным намерением источника, страницы и версии; меняет только отображение этого окна.</summary>
    public AsyncUiCommand FitSelectionCommand { get; private set; } = null!;

    /// <summary>Принимает только измеренные параметры платформы; одинаковые измерения не вызывают циклы PropertyChanged и отрисовки.</summary>
    public void SetDisplayMetrics(EditorViewportMetrics metrics)
    {
        metrics.Validate(); if (IsClosed || displayMetrics == metrics) return;
        displayMetrics = metrics; Changed();
    }
    /// <summary>Записывает фактические конечные логические смещения представления; обработчик прокрутки не обрабатывает изображение и не сохраняет содержимое.</summary>
    public void RecordDisplayScroll(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || x < 0 || y < 0) throw new ArgumentException("Invalid display scroll.");
        if (IsClosed || resolving || displayState.X == x && displayState.Y == y) return;
        displayState = displayState with { X = x, Y = y };
    }
    private void InitializeDisplayCommands()
    {
        FitSelectionCommand = LocalCommand(_ => CanNavigate, parameter => parameter is EditorCropIntent capture &&
            displayMetrics is not null && ActivePage is { IsIncluded: true } page && page.Id == capture.Page &&
            IsCurrentPageIntent(capture.Page, capture.Revision) && page.Geometry.AllowsCrop(capture.SourceBounds) &&
            capture.SourceBounds.Intersect(page.Crop) == capture.SourceBounds, parameter =>
        {
            var result = EditorDisplayGeometry.FitSelection(ActivePage!, ((EditorCropIntent)parameter!).SourceBounds, displayMetrics!.Value);
            displayState = new(EditorDisplayMode.PixelPercent, result.Scale, result.ScrollX, result.ScrollY); Changed();
        });
        DisplayModeCommand = LocalCommand(_ => CanNavigate, parameter => parameter is EditorDisplayMode mode && Enum.IsDefined(mode) &&
            (mode != EditorDisplayMode.PhysicalSize || CanDisplayPhysicalSize), parameter =>
        { displayState = displayState with { Mode = (EditorDisplayMode)parameter!, X = 0, Y = 0 }; Changed(); });
        DisplayScaleCommand = LocalCommand(_ => CanNavigate, parameter => parameter is double scale && double.IsFinite(scale) &&
            scale >= EditorDisplayGeometry.MinimumScale && scale <= EditorDisplayGeometry.MaximumScale,
            parameter => ZoomTo((double)parameter!));
        ZoomInCommand = LocalCommand(_ => CanNavigate, _ => DisplayLayout is not null,
            _ => ZoomTo(Math.Clamp(DisplayLayout!.PixelScaleX * 1.1, EditorDisplayGeometry.MinimumScale, EditorDisplayGeometry.MaximumScale)));
        ZoomOutCommand = LocalCommand(_ => CanNavigate, _ => DisplayLayout is not null,
            _ => ZoomTo(Math.Clamp(DisplayLayout!.PixelScaleX / 1.1, EditorDisplayGeometry.MinimumScale, EditorDisplayGeometry.MaximumScale)));
    }
    /// <summary>Сохраняет относительное положение центра области просмотра на странице при переходе от вписывания или физического режима к явному масштабу.</summary>
    private void ZoomTo(double scale)
    {
        var old = DisplayLayout; var metrics = displayMetrics;
        displayState = displayState with { Mode = EditorDisplayMode.PixelPercent, Scale = scale };
        if (old is not null && metrics is { } viewport && DisplayLayout is { } next)
        {
            double x = (displayState.X + viewport.Width / 2) / old.Width * next.Width - viewport.Width / 2;
            double y = (displayState.Y + viewport.Height / 2) / old.Height * next.Height - viewport.Height / 2;
            displayState = displayState with
            {
                X = Math.Clamp(x, 0, Math.Max(0, next.Width - viewport.Width)),
                Y = Math.Clamp(y, 0, Math.Max(0, next.Height - viewport.Height))
            };
        }
        Changed();
    }
    /// <summary>Запоминает только посещённые идентификаторы текущего графа; удалённые идентификаторы импорта не накапливаются сверх ограничения страниц графа.</summary>
    private void DisplaySelectionChanged(Guid? previous, Guid? next, bool graphChanged = false)
    {
        if (graphChanged && projection is { } graph)
            foreach (var id in pageDisplays.Keys.Where(id => !graph.Indices.ContainsKey(id)).ToArray()) pageDisplays.Remove(id);
        if (previous == next) return;
        if (previous is { } old && projection?.Indices.ContainsKey(old) == true) pageDisplays[old] = displayState;
        displayState = next is { } current && pageDisplays.TryGetValue(current, out var remembered)
            ? remembered : new(EditorDisplayMode.FitWidth, 1, 0, 0);
    }
    /// <summary>Небольшие независимые от среды метаданные просмотра; текущий граф страниц ограничивает сохранённые идентификаторы, освобождение управляет всеми ссылками.</summary>
    private sealed record DisplayState(EditorDisplayMode Mode, double Scale, double X, double Y);
}
