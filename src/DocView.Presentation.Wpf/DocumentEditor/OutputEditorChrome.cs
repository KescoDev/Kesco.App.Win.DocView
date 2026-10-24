using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Fresh shared output-editor chrome for live images and unavailable states; no source or frame is retained here.</summary>
internal sealed class OutputEditorChrome
{
    internal WrapPanel Output { get; } = new() { Margin = new Thickness(3), MinHeight = 27 };
    internal WrapPanel View { get; } = new() { Margin = new Thickness(3, 0, 3, 3), MinHeight = 28 };
    private readonly Dictionary<string, FrameworkElement> controls = [];
    internal T Control<T>(string id) where T : FrameworkElement => (T)controls[id];
    internal OutputEditorChrome(ToggleButton? thumbnails = null)
    {
        AutomationProperties.SetAutomationId(Output, "Editor.OutputToolbar"); AutomationProperties.SetAutomationId(View, "Editor.ViewToolbar");
        Output.Children.Add(new TextBlock { Text = "Документ:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 5, 0) });
        Choice("Editor.Format", new Dictionary<EditingOutputFormat, string> { [EditingOutputFormat.Tiff] = "TIF", [EditingOutputFormat.Pdf] = "PDF" });
        Output.Children.Add(new TextBlock { Text = "Страница:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 3, 0) });
        Choice("Editor.Color", new Dictionary<EditingColorMode, string> { [EditingColorMode.Preserve] = "Исходный цвет", [EditingColorMode.Color] = "Цветная", [EditingColorMode.Grayscale] = "Оттенки серого", [EditingColorMode.BlackWhite] = "Чёрно-белая" });
        Choice("Editor.AnnotationOutput", new Dictionary<EditingAnnotationOutput, string> { [EditingAnnotationOutput.Keep] = "Сохранить заметки", [EditingAnnotationOutput.Burn] = "Внедрить заметки", [EditingAnnotationOutput.Remove] = "Убрать заметки" });
        Choice("Editor.StampOutput", new Dictionary<EditingStampOutput, string> { [EditingStampOutput.Burn] = "Внедрить штампы", [EditingStampOutput.Remove] = "Убрать штампы" });
        Button(Output, "Editor.Apply", "Применить к…");
        Button(View, "Editor.Undo", "Отменить"); Button(View, "Editor.Redo", "Повторить");
        var show = thumbnails ?? new ToggleButton(); show.Content = CommandIcons.Content("Editor.ShowThumbnails", "Миниатюры", true); show.ToolTip = "Миниатюры";
        show.Width = 28; show.Height = 26; show.Margin = new Thickness(2, 0, 4, 0); show.VerticalAlignment = VerticalAlignment.Center;
        Add(View, show, "Editor.ShowThumbnails", "Миниатюры");
        Button(View, "Editor.Previous", "Предыдущая");
        Add(View, new ComboBox { IsEditable = true, IsTextSearchEnabled = false, Width = 52, Margin = new Thickness(2), MaxDropDownHeight = 250 }, "Editor.PageNumber", "Номер страницы");
        var total = new TextBlock { Text = "/ 0", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0) };
        total.Loaded += (_, _) => total.Width = Measure(total, "/ " + DocumentEditingState.MaximumPages);
        Add(View, total, "Editor.PageTotal", "Число страниц");
        Button(View, "Editor.Next", "Следующая");
        Add(View, new ComboBox { IsEditable = true, IsTextSearchEnabled = false, Width = 135, Margin = new Thickness(2) }, "Editor.ZoomMode", "Масштаб просмотра");
        Button(View, "Editor.ZoomIn", "Увеличить"); Button(View, "Editor.ZoomOut", "Уменьшить");
        Button(View, "Editor.RotateLeft", "Повернуть влево"); Button(View, "Editor.RotateRight", "Повернуть вправо");
        Add(View, new ToggleButton { Content = CommandIcons.Content("Editor.Fragment", "Выделить фрагмент", true), ToolTip = "Выделить фрагмент", Width = 28, Height = 26 }, "Editor.Fragment", "Выделить фрагмент");
    }
    private void Add(Panel parent, FrameworkElement control, string id, string caption)
    { AutomationProperties.SetAutomationId(control, id); AutomationProperties.SetName(control, caption); controls.Add(id, control); parent.Children.Add(control); }
    private void Choice<T>(string id, Dictionary<T, string> choices) where T : struct, Enum
    {
        var combo = new ComboBox { SelectedValuePath = "Tag", Margin = new Thickness(2), MinWidth = id == "Editor.Format" ? 55 : 85, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var choice in choices) combo.Items.Add(new ComboBoxItem { Content = choice.Value, Tag = choice.Key });
        string? measuredFont = null;
        void ReserveWidth()
        {
            string font = $"{combo.FontFamily.Source}|{combo.FontSize}|{combo.FontWeight}|{combo.FontStyle}";
            if (font == measuredFont) return;
            measuredFont = font;
            combo.Width = Math.Max(combo.MinWidth, choices.Values.Max(text => Measure(combo, text)) + SystemParameters.VerticalScrollBarWidth + 16 + combo.Padding.Left + combo.Padding.Right);
        }
        combo.Loaded += (_, _) => { measuredFont = null; ReserveWidth(); };
        combo.SizeChanged += (_, _) => ReserveWidth();
        Add(Output, combo, id, id switch { "Editor.Format" => "Формат документа", "Editor.Color" => "Цвет страницы", "Editor.AnnotationOutput" => "Сохранение заметок", _ => "Сохранение штампов" });
    }
    private static double Measure(FrameworkElement owner, string text)
    {
        var label = new TextBlock { Text = text, FlowDirection = owner.FlowDirection };
        if (owner is Control control)
        { label.FontFamily = control.FontFamily; label.FontSize = control.FontSize; label.FontWeight = control.FontWeight; label.FontStyle = control.FontStyle; label.FontStretch = control.FontStretch; }
        else if (owner is TextBlock block)
        { label.FontFamily = block.FontFamily; label.FontSize = block.FontSize; label.FontWeight = block.FontWeight; label.FontStyle = block.FontStyle; label.FontStretch = block.FontStretch; }
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return Math.Ceiling(label.DesiredSize.Width);
    }
    private void Button(Panel parent, string id, string caption)
    {
        var content = CommandIcons.Content(id, caption, true);
        var button = new Button
        {
            Content = content,
            ToolTip = caption,
            Width = content is Image ? 28 : double.NaN,
            Height = 26,
            Padding = new Thickness(3),
            Margin = new Thickness(0, 0, 2, 0),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent
        };
        if (id is "Editor.Previous" or "Editor.Next") StableNavigationButton.Apply(button); Add(parent, button, id, caption);
    }
    internal FrameworkElement Unavailable(string reason)
    {
        Output.IsEnabled = View.IsEnabled = false;
        var panel = new DockPanel(); DockPanel.SetDock(Output, Dock.Top); DockPanel.SetDock(View, Dock.Top);
        panel.Children.Add(Output); panel.Children.Add(View);
        panel.Children.Add(new TextBlock { Text = reason, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }); return panel;
    }
}
