using System.Windows;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Places command groups consecutively, sharing constrained width through their native overflow menus.</summary>
internal sealed class AdjacentToolBarPanel : Panel
{
    private double[] widths = [];
    private readonly Dictionary<UIElement, double> natural = [];

    protected override Size MeasureOverride(Size availableSize)
    {
        widths = new double[InternalChildren.Count];
        double total = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            if (!natural.TryGetValue(child, out var measured) || child is not ToolBar { IsOverflowOpen: true })
            {
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                natural[child] = measured = child.DesiredSize.Width;
            }
            // Remeasuring a toolbar without a width while its popup is open would
            // temporarily empty its overflow collection and close that popup.
            total += widths[i] = measured;
        }
        if (total > availableSize.Width && widths.Length == 2)
        {
            // A short group gives unused space to its neighbour. Both groups retain
            // room for their normal overflow affordance at the main window minimum.
            double first = Math.Min(widths[0], availableSize.Width / 2);
            double second = Math.Min(widths[1], availableSize.Width - first);
            widths[0] = Math.Min(widths[0], availableSize.Width - second);
            widths[1] = second;
        }
        double height = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            child.Measure(new Size(widths[i], availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(Math.Min(total, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double left = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(new Rect(left, 0, widths[i], finalSize.Height));
            left += widths[i];
        }
        return finalSize;
    }
}
