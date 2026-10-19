using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using System.Windows.Media.Imaging;

namespace DocView.Presentation.Wpf;

/// <summary>Одно ограниченное отображение текущей страницы с переносимым состоянием перетаскивания фрагмента и аннотаций.</summary>
/// <remarks>The surface owns this visual and its two metadata-only interaction models. Native units
/// are obtained from the current DisplayLayout exactly once; source inverse transforms remain in Core.
/// The only pixels owned here are the changed frame's frozen WPF copy. Capture loss/Esc cancel local
/// gestures; one observed move command commits after mouse-up. No native/file/DB operations live here.</remarks>
internal sealed class EditorPageCanvas : Grid, IDisposable
{
    /// <summary>Предоставляет страницу как фокусируемую цель клавиатуры и контекстного меню без раскрытия пикселей документа.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PagePeer(this);
    private sealed class PagePeer(EditorPageCanvas owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(EditorPageCanvas);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
    }
    private readonly DocumentEditorViewModel editor;
    private readonly ILogger logger;
    private readonly Image image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Image detailImage = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Canvas detailLayer = new() { IsHitTestVisible = false };
    private readonly Canvas overlay = new() { IsHitTestVisible = false };
    private readonly Rectangle outline = new() { Stroke = Brushes.Black, StrokeThickness = 1, StrokeDashArray = new DoubleCollection([4, 3]), Fill = Brushes.Transparent };
    private PageFrame? displayed;
    private PageFrame? displayedDetail;
    private bool disposed, releasing, committing;
    internal EditorPageSelectionViewModel Selection { get; }
    internal EditorAnnotationInteractionViewModel Annotations { get; }
    internal bool FragmentMode { get; set; }
    internal event EventHandler? SelectionCompleted;

    internal EditorPageCanvas(DocumentEditorViewModel editor, ILogger logger)
    {
        this.editor = editor; this.logger = logger; Selection = new(editor); Annotations = new(editor);
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top; Background = Brushes.White; Focusable = true; ClipToBounds = true;
        AutomationProperties.SetAutomationId(this, "Editor.Page");
        Children.Add(image); Children.Add(detailLayer); detailLayer.Children.Add(detailImage);
        Children.Add(overlay); overlay.Children.Add(outline);
        editor.PropertyChanged += Changed; Selection.PropertyChanged += Changed; Annotations.PropertyChanged += Changed;
        MouseLeftButtonDown += Down; MouseMove += Move; MouseLeftButtonUp += Up;
        LostMouseCapture += (_, _) => { if (!releasing) CancelGesture(); };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { CancelGesture(); args.Handled = true; } };
        Refresh();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Refresh();

    /// <summary>Читает текущие разрешённые свойства при каждом изменении метаданных; устаревшие изображения не сохраняются в представлении.</summary>
    internal void Refresh()
    {
        if (disposed) return;
        var layout = editor.DisplayLayout;
        Width = layout?.Width ?? 0; Height = layout?.Height ?? 0;
        var frame = layout is null ? null : editor.Frame;
        if (!ReferenceEquals(displayed, frame)) { displayed = frame; image.Source = frame is null ? null : EditorFrameImage.Create(frame); }
        var detail = layout is null ? null : editor.CurrentRenderedDetail?.Frame;
        if (!ReferenceEquals(displayedDetail, detail))
        {
            displayedDetail = detail; detailImage.Source = detail is null ? null : EditorFrameImage.Create(detail);
            if (detailImage.Source is BitmapSource bitmap && editor.CurrentDetailViewport is { } receiptViewport)
                DetailPublicationDiagnostics.Write(logger, "Editor", new
                { editor.ArchiveKey, Page = editor.ActivePage?.Id, Revision = editor.State?.Graph.Revision, editor.DetailGeneration,
                    editor.AnnotationView, editor.DisplayMode, editor.DisplayScale, editor.DisplayScrollX, editor.DisplayScrollY,
                    Crop = editor.ActivePage?.Crop, Transform = editor.ActivePage?.Transform },
                    bitmap, receiptViewport, VisualTreeHelper.GetDpi(this), editor.DetailGeneration,
                    editor.ArchiveKey?.Image.ImageId ?? 0, editor.ActivePage?.SourcePageIndex ?? 0,
                    editor.State?.Graph.Revision ?? 0, editor.ActivePage?.Id ?? Guid.Empty);
        }
        if (editor.CurrentDetailViewport is { } viewport)
        {
            Canvas.SetLeft(detailImage, viewport.Placement.X); Canvas.SetTop(detailImage, viewport.Placement.Y);
            detailImage.Width = viewport.Placement.Width; detailImage.Height = viewport.Placement.Height;
        }
        DrawOutline();
        if (IsMouseCaptured && !Selection.IsSelecting && !Annotations.IsDragging) ReleaseCapture();
    }
    private EditingPoint? Point(MouseEventArgs args)
    {
        if (editor.DisplayLayout is not { } layout || editor.CurrentRenderedPage is null) return null;
        var point = args.GetPosition(this); return layout.ToDisplayedNative(new(point.X, point.Y));
    }
    private void Down(object sender, MouseButtonEventArgs args)
    {
        if (disposed || committing || Point(args) is not { } point) return;
        Focus(); bool started;
        if (FragmentMode) { Annotations.Clear(); started = Selection.Begin(point); }
        else
        {
            Selection.Clear(); started = Annotations.Begin(point);
            if (!started && Annotations.HitTest(point) is { } hit) editor.SelectAnnotation(hit.Annotation);
        }
        if (started) { CaptureMouse(); args.Handled = true; }
    }
    private void Move(object sender, MouseEventArgs args)
    {
        if (disposed || Point(args) is not { } point) return;
        if (IsMouseCaptured)
        {
            if (Selection.IsSelecting) Selection.Update(point);
            else if (Annotations.IsDragging) Annotations.Update(point);
            args.Handled = true;
        }
        else Cursor = FragmentMode ? Cursors.Cross : Annotations.HitTest(point)?.DisplayBorder switch
        {
            EditorAnnotationBorder.Left or EditorAnnotationBorder.Right => Cursors.SizeWE,
            EditorAnnotationBorder.Top or EditorAnnotationBorder.Bottom => Cursors.SizeNS,
            _ => Cursors.Arrow
        };
    }
    private async void Up(object sender, MouseButtonEventArgs args)
    {
        if (disposed || !IsMouseCaptured) return;
        EditorAnnotationMove? move = null; bool completed = false;
        try
        {
            if (Point(args) is { } point)
            {
                if (Selection.IsSelecting) completed = Selection.End(point);
                else if (Annotations.IsDragging) move = Annotations.End(point);
            }
            else CancelGesture();
            ReleaseCapture(); args.Handled = true;
            if (completed) SelectionCompleted?.Invoke(this, EventArgs.Empty);
            if (move is not null)
            {
                committing = true;
                try { await editor.MoveAnnotationCommand.ExecuteAsync(move); }
                finally { committing = false; Annotations.Clear(); }
            }
        }
        finally { if (IsMouseCaptured) ReleaseCapture(); }
    }
    private void ReleaseCapture()
    { releasing = true; try { ReleaseMouseCapture(); } finally { releasing = false; } }
    internal void CancelGesture()
    { Selection.Clear(); Annotations.Clear(); if (IsMouseCaptured) ReleaseCapture(); }
    private void DrawOutline()
    {
        var bounds = Annotations.DisplayBounds ?? Selection.DisplaySelection;
        if (bounds is null && editor.SelectedAnnotation?.Bounds is { } source && editor.ActivePage is { } active)
            bounds = EditingRectangle.Between(active.Transform.ToDisplay(new(source.X, source.Y), active.Crop),
                active.Transform.ToDisplay(new(source.Right, source.Bottom), active.Crop));
        if (editor.DisplayLayout is not { } layout || bounds is not { } native)
        { outline.Visibility = Visibility.Collapsed; return; }
        var start = layout.ToView(new(native.X, native.Y)); var end = layout.ToView(new(native.Right, native.Bottom));
        Canvas.SetLeft(outline, start.X); Canvas.SetTop(outline, start.Y);
        outline.Width = Math.Max(0, end.X - start.X); outline.Height = Math.Max(0, end.Y - start.Y); outline.Visibility = Visibility.Visible;
    }
    /// <summary>Отключает визуальные обработчики и освобождает ссылки взаимодействия и пикселей до завершения команд редактором-владельцем.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true; CancelGesture();
        editor.PropertyChanged -= Changed; Selection.PropertyChanged -= Changed; Annotations.PropertyChanged -= Changed;
        Selection.Dispose(); Annotations.Dispose(); displayed = null; image.Source = null;
    }
}
