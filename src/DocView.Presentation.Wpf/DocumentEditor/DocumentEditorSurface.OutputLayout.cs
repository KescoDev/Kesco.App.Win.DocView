using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentEditorSurface
{
    private OutputEditorLayout? outputLayout;
    internal double OutputMinimumWidth => outputLayout?.MinimumContentWidth ?? 0;
    internal event Action? OutputMinimumWidthChanged;

    private void ConfigureOutputLayout(Grid area, ColumnDefinition pageColumn, FrameworkElement footer)
    {
        var chrome = outputChrome ?? throw new InvalidOperationException("Output chrome must exist before its shared layout.");
        outputLayout = new OutputEditorLayout(chrome.Output, chrome.View, new AdornerDecorator { Child = area }, area,
            thumbnailColumn, splitterColumn, pageColumn, scroll, footer, thumbnailSplitter);
        outputLayout.MinimumContentWidthChanged += () => OutputMinimumWidthChanged?.Invoke();
        outputLayout.SetThumbnailsVisible(showThumbnails.IsChecked == true && editor.Pages.Count > 0);
        Children.Add(outputLayout);
    }

    private void ConstrainOutputLayout() => outputLayout?.SetThumbnailsVisible(showThumbnails.IsChecked == true && editor.Pages.Count > 0);
}
