using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentContentSurface
{
    private readonly ComboBox zoom = new() { Width = 125, Height = 23, IsEditable = true, IsTextSearchEnabled = false };
    private void AddPreviewScaleChoice()
    {
        AutomationProperties.SetAutomationId(zoom, "Preview.ZoomMode"); DialogCaptions.Name(zoom, "Масштаб просмотра");
        zoom.Items.Add(new ComboBoxItem { Content = "По ширине", Tag = EditorDisplayMode.FitWidth });
        zoom.Items.Add(new ComboBoxItem { Content = "По высоте", Tag = EditorDisplayMode.FitHeight });
        zoom.Items.Add(new ComboBoxItem { Content = "Вся страница", Tag = EditorDisplayMode.FitPage });
        foreach (double scale in new[] { .1, .25, .33, .5, .75, 1, 2, 5, 10 })
            zoom.Items.Add(new ComboBoxItem { Content = (scale * 100).ToString("0.#", CultureInfo.CurrentCulture) + "%", Tag = scale });
        zoom.SelectionChanged += (_, _) =>
        {
            if (updating || closing || zoom.SelectedItem is not ComboBoxItem item) return;
            if (item.Tag is EditorDisplayMode mode) preview.SetDisplayMode(mode);
            else if (item.Tag is double scale) preview.SetDisplayScale(scale);
        };
        zoom.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter || closing) return;
            args.Handled = true; zoom.IsDropDownOpen = false;
            if (!preview.SetDisplayPercent(zoom.Text, DesktopLanguagePresentation.Culture(Dispatcher)))
                zoom.ToolTip = "Введите масштаб от 1% до 10000%.";
        };
        toolbar.Children.Add(zoom);
        preview.PropertyChanged += UpdateZoom;
        UpdateZoom(null, new(null));
    }
    private void WirePreviewZoomScroll()
    {
        scroll.PreviewMouseWheel += async (_, args) =>
        {
            if (closing || !preview.IsImageReady || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            args.Handled = true;
            await (args.Delta > 0 ? preview.ZoomInCommand : preview.ZoomOutCommand).ExecuteAsync();
        };
    }
    private void UpdateZoom(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (closing) { preview.PropertyChanged -= UpdateZoom; return; }
        zoom.IsEnabled = preview.IsImageReady;
        if (zoom.IsKeyboardFocusWithin && args.PropertyName is not nameof(PreviewViewModel.DisplayMode) and not nameof(PreviewViewModel.DisplayScale)) return;
        zoom.Text = preview.DisplayMode switch
        {
            EditorDisplayMode.FitWidth => "По ширине", EditorDisplayMode.FitHeight => "По высоте",
            EditorDisplayMode.FitPage => "Вся страница",
            _ => (preview.DisplayScale * 100).ToString("0.##", DesktopLanguagePresentation.Culture(Dispatcher)) + "%"
        };
    }
}
