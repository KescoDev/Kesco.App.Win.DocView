using System.Windows;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Content-width multiline search headers, with the selected row next to the conditions surface.</summary>
/// <remarks>Unlike TabPanel, spare row width is not distributed among headers. Caption measurement and available
/// width determine wrapping; resizing and translated captions can add rows. Dimensions are the measured source
/// header/client inset contract at nominal 11 DIP typography; WPF still owns device scaling.</remarks>
internal sealed class SearchCategoryPanel : Panel
{
    private const double HeaderHeight = 18, HorizontalInset = 2, TopInset = 2, BottomInset = 6;
    public SearchCategoryPanel() { }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren) child.Measure(new Size(double.PositiveInfinity, HeaderHeight));
        var rows = Rows(availableSize.Width);
        double width = rows.Count == 0 ? 0 : rows.Max(row => row.Sum(child => child.DesiredSize.Width));
        return new Size(width + 2 * HorizontalInset, TopInset + rows.Count * HeaderHeight + BottomInset);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rows = Rows(finalSize.Width);
        int selectedRow = rows.FindIndex(row => row.OfType<TabItem>().Any(item => item.IsSelected));
        // Native multiline tabs cycle the selected row to the bottom without stretching any caption.
        int first = selectedRow < 0 ? 0 : (selectedRow + 1) % rows.Count;
        for (int displayed = 0; displayed < rows.Count; displayed++)
        {
            double x = HorizontalInset;
            foreach (UIElement child in rows[(first + displayed) % rows.Count])
            {
                child.Arrange(new Rect(x, TopInset + displayed * HeaderHeight, child.DesiredSize.Width, HeaderHeight));
                x += child.DesiredSize.Width;
            }
        }
        return finalSize;
    }

    private List<List<UIElement>> Rows(double width)
    {
        var rows = new List<List<UIElement>>();
        double available = Math.Max(0, width - 2 * HorizontalInset), used = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            if (rows.Count == 0 || used > 0 && used + child.DesiredSize.Width > available)
            { rows.Add([]); used = 0; }
            rows[^1].Add(child); used += child.DesiredSize.Width;
        }
        return rows;
    }
}
