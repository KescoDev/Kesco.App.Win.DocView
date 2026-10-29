using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace DocView.Presentation.Wpf;

/// <summary>Shared output chrome, usable page space and preferred split widths for live and unavailable images.</summary>
/// <remarks>Narrow scrolling reserves one measured existing control row of page content, plus its actual chrome.
/// This supports the declared window minimum without claiming exact legacy AutoScroll geometry.</remarks>
internal sealed class OutputEditorLayout : DockPanel
{
    private const double ThumbnailMinimum = 50, PageMinimum = 25;
    private readonly WrapPanel output;
    private readonly ToolBar view;
    private readonly ScrollViewer header;
    private readonly FrameworkElement? footer;
    private readonly FrameworkElement pageClient;
    private readonly Grid area;
    private readonly ColumnDefinition thumbnailColumn, splitterColumn, pageColumn;
    private readonly GridSplitter? splitter;
    private DispatcherOperation? constrain;
    private bool thumbnailsVisible = true;
    internal double MinimumContentWidth { get; private set; }
    internal event Action? MinimumContentWidthChanged;

    internal OutputEditorLayout(WrapPanel output, ToolBar view, FrameworkElement body, Grid area,
        ColumnDefinition thumbnailColumn, ColumnDefinition splitterColumn, ColumnDefinition pageColumn,
        FrameworkElement pageClient, FrameworkElement? footer = null, GridSplitter? splitter = null)
    {
        this.output = output; this.view = view; this.area = area; this.thumbnailColumn = thumbnailColumn;
        this.splitterColumn = splitterColumn; this.pageColumn = pageColumn; this.pageClient = pageClient;
        this.footer = footer; this.splitter = splitter;
        header = new ScrollViewer
        {
            Content = output, CanContentScroll = false, Focusable = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0), BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top
        };
        SetDock(header, Dock.Top); Children.Add(header); SetDock(view, Dock.Top); Children.Add(view);
        if (footer is not null) { SetDock(footer, Dock.Bottom); Children.Add(footer); }
        Children.Add(body);
        area.SizeChanged += (_, _) => RequestPaneConstraint();
        Loaded += (_, _) => RequestPaneConstraint();
        Unloaded += (_, _) => { constrain?.Abort(); constrain = null; };
        if (splitter is not null) splitter.DragCompleted += (_, _) => RequestPaneConstraint();
        ConstrainPanes();
    }

    internal void SetThumbnailsVisible(bool visible)
    {
        if (thumbnailsVisible != visible) { thumbnailsVisible = visible; InvalidateMeasure(); }
        RequestPaneConstraint();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width;
        if (double.IsFinite(width) && width > 0)
        {
            // Measure the owned source wrap at finite width and unbounded height before
            // the scroll host remeasures it. Current scroll mode cannot bias this budget.
            output.Measure(new Size(width, double.PositiveInfinity));
            double wrappedHeight = output.DesiredSize.Height;
            var row = SourceRowSize();
            view.Measure(new Size(width, double.PositiveInfinity));
            footer?.Measure(new Size(width, double.PositiveInfinity));
            double margin = output.Margin.Left + output.Margin.Right;
            double available = Math.Max(0, width - margin);
            bool needsScroll = row.Width > available;
            if (double.IsFinite(availableSize.Height))
            {
                double fixedHeight = view.DesiredSize.Height + (footer?.DesiredSize.Height ?? 0);
                double bodyChrome = area.Margin.Top + area.Margin.Bottom + PageChromeCapacityHeight();
                // The minimum visible page/status region is one actual source control
                // row, not a new fixed reserve or a larger window minimum.
                double total = wrappedHeight + fixedHeight + bodyChrome + row.Height;
                if (double.IsFinite(total) && total > availableSize.Height) needsScroll = true;
            }
            var mode = needsScroll ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            if (header.HorizontalScrollBarVisibility != mode) header.HorizontalScrollBarVisibility = mode;
        }
        return base.MeasureOverride(availableSize);
    }

    private Size SourceRowSize()
    {
        double width = 0, height = 0;
        foreach (UIElement child in output.Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            double childWidth = child.DesiredSize.Width, childHeight = child.DesiredSize.Height;
            if (child is FrameworkElement element)
            {
                if (double.IsFinite(element.Width)) childWidth = Math.Max(childWidth,
                    Math.Max(element.Width, element.MinWidth) + element.Margin.Left + element.Margin.Right);
                if (double.IsFinite(element.Height)) childHeight = Math.Max(childHeight,
                    Math.Max(element.Height, element.MinHeight) + element.Margin.Top + element.Margin.Bottom);
            }
            if (double.IsFinite(childWidth) && childWidth >= 0) width = Math.Max(width, childWidth);
            if (double.IsFinite(childHeight) && childHeight >= 0) height = Math.Max(height, childHeight);
        }
        return new Size(width, height);
    }

    private double PageChromeCapacityHeight()
    {
        Thickness border = pageClient is Control control ? control.BorderThickness : pageClient is Border frame ? frame.BorderThickness : default;
        Thickness padding = pageClient is Control padded ? padded.Padding : pageClient is Border paddedFrame ? paddedFrame.Padding : default;
        double chrome = border.Top + border.Bottom + padding.Top + padding.Bottom;
        // Reserve the real scrollbar capacity independently of the previous viewport.
        // Computed visibility is an output of layout and would make the header choice history-dependent.
        if (pageClient is ScrollViewer)
            chrome += SystemParameters.HorizontalScrollBarHeight;
        return double.IsFinite(chrome) && chrome >= 0 ? chrome : 0;
    }

    private void RequestPaneConstraint()
    {
        if (constrain is { Status: DispatcherOperationStatus.Pending }) return;
        constrain = Dispatcher.InvokeAsync(() => { constrain = null; ConstrainPanes(); }, DispatcherPriority.ContextIdle);
    }

    private void ConstrainPanes()
    {
        if (splitter?.IsDragging == true) return;
        double gap = thumbnailsVisible ? splitterColumn.Width.Value : 0;
        double margins = area.Margin.Left + area.Margin.Right;
        if (!double.IsFinite(gap) || gap < 0 || !double.IsFinite(margins) || margins < 0) return;
        if (pageColumn.MinWidth != PageMinimum) pageColumn.MinWidth = PageMinimum;
        double minimum = thumbnailsVisible ? ThumbnailMinimum : 0;
        if (thumbnailColumn.MinWidth != minimum) thumbnailColumn.MinWidth = minimum;
        if (!thumbnailsVisible)
        {
            if (!double.IsPositiveInfinity(thumbnailColumn.MaxWidth)) thumbnailColumn.MaxWidth = double.PositiveInfinity;
        }
        else
        {
            double allocated = LayoutInformation.GetLayoutSlot(area).Width;
            if (double.IsFinite(allocated) && allocated > 0)
            {
                double maximum = Math.Max(ThumbnailMinimum, Math.Max(0, allocated - margins) - gap - PageMinimum);
                if (thumbnailColumn.MaxWidth != maximum) thumbnailColumn.MaxWidth = maximum;
            }
        }
        double required = minimum + gap + PageMinimum + margins;
        if (MinimumContentWidth != required)
        {
            MinimumContentWidth = required;
            MinimumContentWidthChanged?.Invoke();
        }
    }
}
