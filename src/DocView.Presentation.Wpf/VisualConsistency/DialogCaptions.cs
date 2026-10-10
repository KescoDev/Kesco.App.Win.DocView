using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit source-known captions only; bound/user/provider values never enter this helper.</summary>
internal static class DialogCaptions
{
    internal static T Static<T>(T target, DependencyProperty property) where T : DependencyObject
    { DesktopLanguagePresentation.Mark(target, property); return target; }
    internal static TextBlock Text(string source)
    {
        var text = new TextBlock { Text = source, TextWrapping = TextWrapping.Wrap };
        DesktopLanguagePresentation.Mark(text, TextBlock.TextProperty); return text;
    }
    internal static void Name(UIElement input, string source)
    {
        AutomationProperties.SetName(input, source);
        DesktopLanguagePresentation.Mark(input, AutomationProperties.NameProperty);
    }
    internal static T Named<T>(T input, string source) where T : UIElement
    { Name(input, source); return input; }
    internal static void Associate(UIElement input, TextBlock label, string source)
    { DesktopLanguagePresentation.Mark(label, TextBlock.TextProperty); AutomationProperties.SetLabeledBy(input, label); Name(input, source); }
}
