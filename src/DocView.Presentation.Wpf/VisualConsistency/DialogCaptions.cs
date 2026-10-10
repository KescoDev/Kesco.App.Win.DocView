using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Globalization;
using DocView.Presentation.Core;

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
    /// <summary>Use only for closed, source-owned string choices; selected values remain unchanged.</summary>
    internal static ComboBox StaticChoices(ComboBox input)
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        var binding = new MultiBinding { Converter = new ChoiceCaption() };
        binding.Bindings.Add(new Binding("."));
        binding.Bindings.Add(new Binding(nameof(Window.Language)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Window), 1) });
        text.SetBinding(TextBlock.TextProperty, binding);
        input.ItemTemplate = new DataTemplate { VisualTree = text }; return input;
    }
    private sealed class ChoiceCaption : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values[0] is string source ? UiTextCatalog.Translate(source,
                values.ElementAtOrDefault(1) is XmlLanguage language ? language.GetSpecificCulture().TwoLetterISOLanguageName : culture.TwoLetterISOLanguageName)
                : DependencyProperty.UnsetValue;
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    internal static void Associate(UIElement input, TextBlock label, string source)
    { DesktopLanguagePresentation.Mark(label, TextBlock.TextProperty); AutomationProperties.SetLabeledBy(input, label); Name(input, source); }
}
