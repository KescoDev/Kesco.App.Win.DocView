using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Measures populated page ordinals against the real editable text viewport, retaining source-empty width.</summary>
internal static class OutputPageNumberWidth
{
    private sealed class CachedText
    {
        internal object? Key;
        internal string Label = "";
        internal double Width;
    }
    private static readonly ConditionalWeakTable<ComboBox, CachedText> textMeasurements = new();
    internal readonly record struct Measurement(double RequiredWidth, double TextWidth, double? ChromeWidth,
        double? TextViewportWidth, bool UsedSourceMinimumFallback);

    internal static Measurement Measure(ComboBox number, int count)
    {
        if (count <= 0) return new(20, 0, null, null, false);
        if (count > DocumentEditingState.MaximumPages) throw new ArgumentOutOfRangeException(nameof(count));
        number.ApplyTemplate();
        var input = number.Template?.FindName("PART_EditableTextBox", number) as TextBox;
        input?.ApplyTemplate();
        Control font = input ?? (Control)number;
        var dpi = VisualTreeHelper.GetDpi(font);
        var culture = CultureInfo.GetCultureInfo(number.Language.IetfLanguageTag);
        var typeface = new Typeface(font.FontFamily, font.FontStyle, font.FontWeight, font.FontStretch);
        var key = (count, typeface, font.FontSize, dpi.PixelsPerDip, font.FlowDirection, culture);
        var cached = textMeasurements.GetValue(number, _ => new CachedText());
        if (!Equals(cached.Key, key))
        {
            double Text(string value) => new FormattedText(value, culture, font.FlowDirection, typeface,
                font.FontSize, font.Foreground, dpi.PixelsPerDip).WidthIncludingTrailingWhitespace;
            var digit = Enumerable.Range(count < 10 ? 1 : 0, count < 10 ? count : 10)
                .Select(value => (Label: value.ToString(CultureInfo.InvariantCulture), Width: Text(value.ToString(CultureInfo.InvariantCulture))))
                .MaxBy(value => value.Width);
            int digits = count.ToString(CultureInfo.InvariantCulture).Length;
            cached.Label = new string(digit.Label[0], digits);
            // A conservative bound uses at most ten real glyph measurements, not 100,000 labels.
            cached.Width = Math.Max(digit.Width * digits, Text(cached.Label)); cached.Key = key;
        }
        var host = input?.Template?.FindName("PART_ContentHost", input) as FrameworkElement;
        // PART_ContentHost itself is not the text viewport: ScrollViewer padding and the
        // render scope's margins can consume its entire width in a compressed ComboBox.
        var textViewport = host switch
        {
            ScrollViewer { Content: FrameworkElement content } => content,
            Decorator { Child: FrameworkElement child } => child,
            _ => null
        };
        double caret = 1 / dpi.DpiScaleX;
        if (textViewport is not null && number.ActualWidth > 0)
        {
            double chrome = Math.Max(0, number.ActualWidth - textViewport.ActualWidth);
            double width = Math.Ceiling((cached.Width + chrome + caret) * dpi.DpiScaleX) / dpi.DpiScaleX;
            return new(width, cached.Width, chrome, textViewport.ActualWidth, false);
        }
        // Before a render scope exists, retain the existing allocation and the source's
        // measured-label + 20 minimum. The next real layout supplies actual template chrome.
        double existing = double.IsFinite(number.Width) ? Math.Max(number.Width, number.ActualWidth) : number.ActualWidth;
        double required = Math.Ceiling(Math.Max(existing, cached.Width + 20 + caret) * dpi.DpiScaleX) / dpi.DpiScaleX;
        return new(required, cached.Width, null, null, true);
    }
}
