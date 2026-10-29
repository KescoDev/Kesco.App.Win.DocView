using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    // Legacy nested SplitContainer: preferred thumbnail150, Panel1Min50,
    // default Panel2Min25. Keep the current WPF splitter5 and both visible panes.
    // Reserving their minima is an intentional narrow-window no-clipping adaptation
    // to legacy's AutoScroll container, not a claim about its shown geometry.
    private const double OutputThumbnailMinimum = 50, OutputPageMinimum = 25;
    private Grid? outputPageArea;
    private ColumnDefinition? outputPageColumn;
    internal double OutputMinimumWidth { get; private set; }
    internal event Action? OutputMinimumWidthChanged;

    private void ConfigureOutputLayout(Grid area, ColumnDefinition pageColumn)
    {
        outputPageArea = area; outputPageColumn = pageColumn;
        area.SizeChanged += (_, _) => ConstrainOutputLayout();
        area.Loaded += (_, _) => ConstrainOutputLayout();
        thumbnailSplitter.DragCompleted += (_, _) => ConstrainOutputLayout();
        ConstrainOutputLayout();
    }

    private void ConstrainOutputLayout()
    {
        if (!outputCopy || closing || thumbnailSplitter.IsDragging || outputPageArea is not { } area || outputPageColumn is not { } pageColumn) return;
        bool visible = showThumbnails.IsChecked == true && editor.Pages.Count > 0;
        double gap = visible ? splitterColumn.Width.Value : 0;
        double margins = area.Margin.Left + area.Margin.Right;
        if (!double.IsFinite(gap) || gap < 0 || !double.IsFinite(margins) || margins < 0) return;
        double required = OutputPageMinimum + (visible ? OutputThumbnailMinimum + gap : 0) + margins;
        if (pageColumn.MinWidth != OutputPageMinimum) pageColumn.MinWidth = OutputPageMinimum;
        double thumbnailMinimum = visible ? OutputThumbnailMinimum : 0;
        if (thumbnailColumn.MinWidth != thumbnailMinimum) thumbnailColumn.MinWidth = thumbnailMinimum;
        if (!visible)
        {
            if (!double.IsPositiveInfinity(thumbnailColumn.MaxWidth)) thumbnailColumn.MaxWidth = double.PositiveInfinity;
        }
        else
        {
            // MaxWidth limits only this arrangement; Width retains the user's requested size.
            // ActualWidth may already overflow its parent; the public layout slot is the allocation.
            double allocated = LayoutInformation.GetLayoutSlot(area).Width;
            if (double.IsFinite(allocated) && allocated > 0)
            {
                double available = Math.Max(0, allocated - margins);
                double maximum = Math.Max(OutputThumbnailMinimum, available - gap - OutputPageMinimum);
                if (thumbnailColumn.MaxWidth != maximum) thumbnailColumn.MaxWidth = maximum;
            }
        }
        if (OutputMinimumWidth != required)
        {
            OutputMinimumWidth = required;
            OutputMinimumWidthChanged?.Invoke();
        }
    }

    private FrameworkElement CreateOutputHeaderViewport(WrapPanel output)
    {
        // Keep the same source-shaped wrapping at ordinary widths. When even one
        // existing control cannot fit, a horizontal scroll row keeps all controls
        // reachable without consuming the page's entire height through wrapping.
        var host = new ScrollViewer
        {
            Content = output, CanContentScroll = false, Focusable = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0), BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top
        };
        bool queued = false;
        void RequestConstraint()
        {
            if (closing || queued) return;
            queued = true;
            _ = Dispatcher.InvokeAsync(() =>
            {
                queued = false;
                if (closing) return;
                double allocated = LayoutInformation.GetLayoutSlot(host).Width;
                double margins = output.Margin.Left + output.Margin.Right;
                if (!double.IsFinite(allocated) || allocated <= 0 || !double.IsFinite(margins) || margins < 0) return;
                double available = Math.Max(0, allocated - margins);
                // Fixed child widths remain known even when DesiredSize was clipped by
                // the narrow measure. Never use the full row extent as the threshold.
                double widest = output.Children.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed)
                    .Select(child => child is FrameworkElement element && double.IsFinite(element.Width)
                        ? Math.Max(child.DesiredSize.Width, Math.Max(element.Width, element.MinWidth) + element.Margin.Left + element.Margin.Right)
                        : child.DesiredSize.Width)
                    .Where(width => double.IsFinite(width) && width >= 0).DefaultIfEmpty(0).Max();
                var mode = widest > available ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
                if (host.HorizontalScrollBarVisibility != mode) host.HorizontalScrollBarVisibility = mode;
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        host.Loaded += (_, _) => RequestConstraint();
        host.SizeChanged += (_, _) => RequestConstraint();
        output.SizeChanged += (_, _) => RequestConstraint();
        return host;
    }
}
