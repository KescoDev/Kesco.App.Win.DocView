using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Globalization;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Только явные известные исходнику подписи; связанные, пользовательские значения и данные поставщика в это средство не передаются.</summary>
internal static class DialogCaptions
{
    internal static T Static<T>(T target, DependencyProperty property) where T : DependencyObject
    { DesktopLanguagePresentation.Mark(target, property); return target; }
    internal static TextBlock Text(string source)
    {
        var text = new TextBlock { Text = source, TextWrapping = TextWrapping.Wrap };
        DesktopLanguagePresentation.Mark(text, TextBlock.TextProperty); return text;
    }
    internal static void Name(DependencyObject input, string source)
        => DesktopLanguagePresentation.SetStatic(input, AutomationProperties.NameProperty, source);
    internal static T Named<T>(T input, string source) where T : UIElement
    { Name(input, source); return input; }
    /// <summary>Используется только для строковых вариантов закрытого исходного набора; выбранные значения не меняются.</summary>
    internal static ComboBox StaticChoices(ComboBox input, string sourceProperty = ".")
    { input.ItemTemplate = StaticChoiceTemplate(sourceProperty); return input; }
    internal static DataTemplate StaticChoiceTemplate(string sourceProperty)
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        var binding = new MultiBinding { Converter = new ChoiceCaption() };
        binding.Bindings.Add(new Binding(sourceProperty));
        binding.Bindings.Add(new Binding(nameof(Window.Language)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Window), 1) });
        text.SetBinding(TextBlock.TextProperty, binding);
        return new DataTemplate { VisualTree = text };
    }
    private sealed class ChoiceCaption : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values[0] is string source ? UiTextCatalog.Translate(source,
                values.ElementAtOrDefault(1) is XmlLanguage language ? language.GetSpecificCulture().TwoLetterISOLanguageName : culture.TwoLetterISOLanguageName)
                : DependencyProperty.UnsetValue;
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    /// <summary>Форматирует проверенный ресурс интерфейса с сохранением исходных аргументов документа и пользователя.</summary>
    internal static void Format(TextBlock target, string sourceFormat, params object[] arguments)
    {
        target.SetBinding(TextBlock.TextProperty, new Binding(nameof(Window.Language))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Window), 1),
            Converter = new FormatCaption(sourceFormat, arguments)
        });
    }
    private sealed class FormatCaption(string source, object[] arguments) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var language = value is XmlLanguage xml ? xml.GetSpecificCulture() : culture;
            return string.Format(language, UiTextCatalog.Translate(source, language.TwoLetterISOLanguageName), arguments);
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    internal static void FormatParagraphs(TextBlock target, (string Format, object[] Values)[] paragraphs)
    {
        target.SetBinding(TextBlock.TextProperty, new Binding(nameof(Window.Language))
        { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Window), 1), Converter = new ParagraphCaptions(paragraphs) });
    }
    private sealed class ParagraphCaptions((string Format, object[] Values)[] paragraphs) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var language = value is XmlLanguage xml ? xml.GetSpecificCulture() : culture;
            return string.Join("\n\n", paragraphs.Select(p => string.Format(language,
                UiTextCatalog.Translate(p.Format, language.TwoLetterISOLanguageName),
                p.Values.Select(x => x is bool flag ? UiTextCatalog.Translate(flag ? "есть" : "нет", language.TwoLetterISOLanguageName) : x).ToArray())));
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    internal static void Associate(UIElement input, TextBlock label, string source)
    { DesktopLanguagePresentation.Mark(label, TextBlock.TextProperty); AutomationProperties.SetLabeledBy(input, label); Name(input, source); }
}
