using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    private const double OutputThumbnailGap = 4;
    private OutputEditorLayout? outputLayout;
    internal double OutputMinimumWidth => outputLayout?.MinimumContentWidth ?? 0;
    internal event Action? OutputMinimumWidthChanged;

    private void ConfigureOutputLayout(Grid area, ColumnDefinition pageColumn, FrameworkElement footer)
    {
        thumbnailSplitter.Width = OutputThumbnailGap;
        splitterColumn.Width = new GridLength(OutputThumbnailGap);
        var chrome = outputChrome ?? throw new InvalidOperationException("Output chrome must exist before its shared layout.");
        chrome.ConfigureLiveVerticalGeometry();
        area.Margin = new Thickness(area.Margin.Left, 3, area.Margin.Right, 3);
        footer.MinHeight = 17;
        footer.Margin = new Thickness(footer.Margin.Left, 3, footer.Margin.Right, 3);
        status.MinHeight = 17;
        status.Margin = new Thickness(status.Margin.Left, 0, status.Margin.Right, 0);
        status.VerticalAlignment = VerticalAlignment.Top;
        outputLayout = new OutputEditorLayout(chrome.Output, chrome.View, new AdornerDecorator { Child = area }, area,
            thumbnailColumn, splitterColumn, pageColumn, scroll, footer, thumbnailSplitter);
        outputLayout.MinimumContentWidthChanged += () => OutputMinimumWidthChanged?.Invoke();
        outputLayout.SetThumbnailsVisible(showThumbnails.IsChecked == true && editor.Pages.Count > 0);
        Children.Add(outputLayout);
    }

    private void ConstrainOutputLayout() => outputLayout?.SetThumbnailsVisible(showThumbnails.IsChecked == true && editor.Pages.Count > 0);

    /// <summary>Centers a fitting output page horizontally while preserving manual and oversized scrolling.</summary>
    private void UpdateOutputPageAlignment()
    {
        if (!outputCopy) return;
        double viewportWidth = scroll.ViewportWidth;
        bool center = (editor.DisplayMode is EditorDisplayMode.FitPage or EditorDisplayMode.FitWidth) &&
            editor.DisplayLayout is { } layout && double.IsFinite(layout.Width) && layout.Width > 0 &&
            double.IsFinite(viewportWidth) && viewportWidth > 0 && layout.Width <= viewportWidth;
        var alignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        if (page.HorizontalAlignment != alignment) page.HorizontalAlignment = alignment;
    }
}
