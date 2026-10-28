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
    internal WrapPanel Output { get; } = new() { Margin = new Thickness(3, 3, 3, 0), MinHeight = 27 };
    internal ToolBar View { get; } = new() { Margin = new Thickness(3, 0, 3, 3), MinHeight = 32, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
    private readonly Dictionary<string, FrameworkElement> controls = [];
    internal T Control<T>(string id) where T : FrameworkElement => (T)controls[id];
    internal OutputEditorChrome(ToggleButton? thumbnails = null)
    {
        ToolBarTray.SetIsLocked(View, true);
        AutomationProperties.SetAutomationId(Output, "Editor.OutputToolbar"); AutomationProperties.SetAutomationId(View, "Editor.ViewToolbar");
        Output.Children.Add(new TextBlock { Text = "Документ:", Width = 85, Height = 21, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 5) });
        Add(Output, new Button { Content = "Имя документа", Width = 100, Height = 21, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 5) }, "Editor.OutputName", "Изменить имя документа");
        Choice("Editor.Format", new Dictionary<EditingOutputFormat, string> { [EditingOutputFormat.Tiff] = "TIF", [EditingOutputFormat.Pdf] = "PDF" }, 48);
        Output.Children.Add(new TextBlock { Text = "Страница:", Width = 70, Height = 21, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) });
        Choice("Editor.Color", new Dictionary<EditingColorMode, string> { [EditingColorMode.Preserve] = "Исходный цвет", [EditingColorMode.Color] = "Цвет", [EditingColorMode.Grayscale] = "Оттенки серого", [EditingColorMode.BlackWhite] = "Ч/Б" }, 107);
        Choice("Editor.AnnotationOutput", new Dictionary<EditingAnnotationOutput, string> { [EditingAnnotationOutput.Keep] = "С заметками", [EditingAnnotationOutput.Burn] = "С внедрёнными заметками", [EditingAnnotationOutput.Remove] = "Без заметок" }, 166);
        Choice("Editor.StampOutput", new Dictionary<EditingStampOutput, string> { [EditingStampOutput.Burn] = "Со штампами", [EditingStampOutput.Remove] = "Без штампов" }, 95);
        Button(Output, "Editor.Apply", "Применить к…");
        Button(View, "Editor.Undo", "Отменить"); Button(View, "Editor.Redo", "Повторить");
        var show = thumbnails ?? new ToggleButton(); show.Content = CommandIcons.Content("Editor.ShowThumbnails", "Миниатюры", true, legacyOutputDisabled: true); show.ToolTip = "Миниатюры";
        show.Width = 28; show.Height = 23; show.Margin = new Thickness(2, 0, 2, 0); show.VerticalAlignment = VerticalAlignment.Center;
        Add(View, show, "Editor.ShowThumbnails", "Миниатюры");
        Button(View, "Editor.Previous", "Предыдущая");
        // Source uses 20 only while empty; the live surface measures populated ordinals and template chrome.
        // Override any toolbar/theme minimum so the measured width, rather than an implicit minimum, wins.
        Add(View, new ComboBox { IsEditable = true, IsTextSearchEnabled = false, Width = 20, MinWidth = 0, Height = 21, Margin = new Thickness(2), MaxDropDownHeight = 250 }, "Editor.PageNumber", "Номер страницы");
        var total = new TextBlock { Text = "/ 0", Visibility = Visibility.Collapsed };
        Add(View, total, "Editor.PageTotal", "Число страниц");
        Button(View, "Editor.Next", "Следующая");
        Add(View, new ComboBox { IsEditable = true, IsTextSearchEnabled = false, Width = 158, Height = 21, Margin = new Thickness(2), Text = "По ширине" }, "Editor.ZoomMode", "Масштаб просмотра");
        Button(View, "Editor.ZoomIn", "Увеличить"); Button(View, "Editor.ZoomOut", "Уменьшить");
        Button(View, "Editor.RotateLeft", "Повернуть влево"); Button(View, "Editor.RotateRight", "Повернуть вправо");
        Add(View, new ToggleButton { Content = CommandIcons.Content("Editor.Fragment", "Выделить фрагмент", true, legacyOutputDisabled: true), ToolTip = "Выделить фрагмент", Width = 24, Height = 23 }, "Editor.Fragment", "Выделить фрагмент");
    }
    private void Add(object parent, FrameworkElement control, string id, string caption)
    {
        AutomationProperties.SetAutomationId(control, id); AutomationProperties.SetName(control, caption); controls.Add(id, control);
        if (parent is Panel panel) panel.Children.Add(control); else ((ItemsControl)parent).Items.Add(control);
    }
    private void Choice<T>(string id, Dictionary<T, string> choices, double width) where T : struct, Enum
    {
        var combo = new ComboBox { SelectedValuePath = "Tag", Margin = new Thickness(0, 0, 7, 5), Width = width, Height = 21, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var choice in choices) combo.Items.Add(new ComboBoxItem { Content = choice.Value, Tag = choice.Key });
        combo.SelectedIndex = 0;
        Add(Output, combo, id, id switch { "Editor.Format" => "Формат документа", "Editor.Color" => "Цвет страницы", "Editor.AnnotationOutput" => "Сохранение заметок", _ => "Сохранение штампов" });
    }
    private void Button(object parent, string id, string caption)
    {
        var content = CommandIcons.Content(id, caption, true, legacyOutputDisabled: true);
        var button = new Button
        {
            Content = content,
            ToolTip = caption,
            Width = content is Image ? 24 : double.NaN,
            Height = 23,
            Padding = new Thickness(2),
            Margin = new Thickness(0, 0, 2, 0),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent
        };
        if (id is "Editor.Previous" or "Editor.Next") StableNavigationButton.Apply(button); Add(parent, button, id, caption);
    }
    internal FrameworkElement Unavailable(string reason)
    {
        Output.IsEnabled = View.IsEnabled = false;
        Control<Button>("Editor.Apply").Visibility = Visibility.Collapsed;
        var format = Control<ComboBox>("Editor.Format"); format.Items.Insert(0, new ComboBoxItem { Content = "?" }); format.SelectedIndex = 0;
        Control<ComboBox>("Editor.Color").SelectedValue = EditingColorMode.Color;
        var panel = new DockPanel(); DockPanel.SetDock(Output, Dock.Top); DockPanel.SetDock(View, Dock.Top);
        panel.Children.Add(Output); panel.Children.Add(View);
        var area = new Grid { Margin = new Thickness(3, 0, 3, 26) };
        area.ColumnDefinitions.Add(new() { Width = new GridLength(150) }); area.ColumnDefinitions.Add(new() { Width = new GridLength(5) }); area.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        area.Children.Add(new Border { BorderThickness = new Thickness(1), BorderBrush = InterfaceBrushes.ControlDark, Background = InterfaceBrushes.Control });
        var page = new Border { BorderThickness = new Thickness(1), BorderBrush = InterfaceBrushes.ControlDark, Background = InterfaceBrushes.AliceBlue };
        Grid.SetColumn(page, 2); area.Children.Add(page);
        if (!string.IsNullOrEmpty(reason)) { var message = new TextBlock { Text = reason, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }; page.Child = message; }
        panel.Children.Add(area); return panel;
    }
}
