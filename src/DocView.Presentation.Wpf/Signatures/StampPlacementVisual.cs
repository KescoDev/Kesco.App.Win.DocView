using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Временный слой штампа зафиксированного кадра внутри существующей области страницы без отрисовки и работы БД при движении указателя.</summary>
/// <remarks>The surface owns this visual only until proposal/cancel. Copies each bounded base/stamp image once;
/// pointer changes update an affine matrix. It borrows the portable model, which the interaction adapter disposes.
/// Source/page/viewport invalidation resolves cancellation and releases every pixel reference and listener.</remarks>
internal sealed class StampPlacementVisual : Grid, IDisposable
{
    /// <summary>Предоставляет интерактивную область указателя средствам доступности и ограниченным сценариям интерфейса; один Grid не имеет объекта автоматизации.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PlacementPeer(this);

    private sealed class PlacementPeer(StampPlacementVisual owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(StampPlacementVisual);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
    }
    private readonly DocumentStampPlacementViewModel model;
    private readonly PageFrame frame;
    private readonly Image stamp;
    private readonly TaskCompletionSource<DocumentStampPlacementProposal?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool disposed;
    internal Task<DocumentStampPlacementProposal?> Completion => completion.Task;
    internal StampPlacementVisual(DocumentStampPlacementViewModel model, PageFrame frame, double width)
    {
        if (!double.IsFinite(width) || width <= 0 || model.Preview is not { } selected) throw new ArgumentException("Invalid stamp visual.");
        this.model = model; this.frame = frame; Width = width; Height = width * frame.Height / frame.Width;
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top; Background = Brushes.Transparent;
        Focusable = true; Cursor = Cursors.Cross; ClipToBounds = true;
        AutomationProperties.SetAutomationId(this, "Stamp.Placement.Surface"); AutomationProperties.SetName(this, "Укажите место штампа; Esc — отмена");
        Children.Add(new Image { Source = EditorFrameImage.Create(frame), Width = Width, Height = Height, Stretch = Stretch.Fill, IsHitTestVisible = false });
        var layer = new Canvas { IsHitTestVisible = false }; Children.Add(layer);
        stamp = new()
        {
            Source = StampViewImage.Create(selected),
            Width = selected.Image.Width,
            Height = selected.Image.Height,
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Hidden
        };
        layer.Children.Add(stamp); model.PropertyChanged += Changed;
        MouseMove += (_, args) => Move(args.GetPosition(this));
        MouseLeftButtonDown += (_, args) =>
        {
            args.Handled = true; Move(args.GetPosition(this));
            if (model.CanCapture) completion.TrySetResult(model.Capture());
        };
        MouseRightButtonDown += (_, args) => { args.Handled = true; Cancel(); };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Cancel(); } };
        Loaded += (_, _) => { if (!disposed) Focus(); };
    }
    private void Move(Point point)
    {
        if (disposed || completion.Task.IsCompleted || point.X < 0 || point.Y < 0 || point.X > Width || point.Y > Height) return;
        model.MovePointer(point.X * frame.Width / Width, point.Y * frame.Height / Height);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (disposed) return;
        if (model.BitmapToPage is not { } bitmap || model.PageToFrame is not { } page || model.Preview is null)
        { stamp.Visibility = Visibility.Hidden; return; }
        (double X, double Y) Map(double x, double y) { var source = bitmap.Map(x, y); return page.Map(source.X, source.Y); }
        var origin = Map(0, 0); var horizontal = Map(1, 0); var vertical = Map(0, 1);
        double sx = Width / frame.Width, sy = Height / frame.Height;
        var matrix = new Matrix((horizontal.X - origin.X) * sx, (horizontal.Y - origin.Y) * sy,
            (vertical.X - origin.X) * sx, (vertical.Y - origin.Y) * sy, origin.X * sx, origin.Y * sy);
        stamp.RenderTransform = new MatrixTransform(matrix); stamp.Visibility = Visibility.Visible;
    }
    internal void Cancel() { if (!disposed) { model.Invalidate(); completion.TrySetResult(null); } }
    public void Dispose()
    {
        if (disposed) return; Cancel(); disposed = true; model.PropertyChanged -= Changed;
        foreach (var image in Children.OfType<Image>()) image.Source = null;
        stamp.Source = null; Children.Clear();
    }
}
