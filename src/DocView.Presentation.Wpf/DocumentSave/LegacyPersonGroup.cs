using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace DocView.Presentation.Wpf;

/// <summary>PersonBlock group client frame with the measured native three-unit sides and header inset.</summary>
/// <remarks>Content remains naturally measured: a 13-unit header, three-unit vertical content margins and
/// the 106-unit PersonBlock produce 125 units. No height cap, clipping or footer compensation is applied.</remarks>
internal static class LegacyPersonGroup
{
    internal static GroupBox Create(FrameworkElement content)
    {
        var group = DialogCaptions.Static(new GroupBox
        { Header = "Лица-контрагенты", Content = content, Background = InterfaceBrushes.Control, Padding = new Thickness(0), MinHeight = 125 }, HeaderedContentControl.HeaderProperty);
        var root = new FrameworkElementFactory(typeof(Grid));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 6, 0, 0));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
        border.SetBinding(Border.BorderBrushProperty, Parent(Control.BorderBrushProperty));
        root.AppendChild(border);
        var stack = new FrameworkElementFactory(typeof(StackPanel));
        var headerBackground = new FrameworkElementFactory(typeof(Border));
        headerBackground.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        headerBackground.SetValue(FrameworkElement.MarginProperty, new Thickness(9, 0, 0, 0));
        headerBackground.SetBinding(Border.BackgroundProperty, Parent(Control.BackgroundProperty));
        var header = new FrameworkElementFactory(typeof(ContentPresenter));
        header.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        header.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        headerBackground.AppendChild(header); stack.AppendChild(headerBackground);
        var body = new FrameworkElementFactory(typeof(ContentPresenter));
        body.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        body.SetValue(FrameworkElement.MarginProperty, new Thickness(3));
        stack.AppendChild(body); root.AppendChild(stack);
        group.Template = new ControlTemplate(typeof(GroupBox)) { VisualTree = root };
        return group;
    }

    private static Binding Parent(DependencyProperty property) => new()
    { Path = new PropertyPath(property), RelativeSource = RelativeSource.TemplatedParent };
}
