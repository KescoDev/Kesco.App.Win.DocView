using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Локальные визуальные элементы каталога, папок, поиска и основной оболочки.</summary>
/// <remarks>Explicit calls affect only the supplied view/control. There are no implicit styles, resource changes,
/// input handlers or controller side effects. The source 8.25-point dialog font is 11 WPF device-independent units;
/// OS DPI scaling remains WPF-owned. These helpers never change commands, focus, binding or lifetime ownership.</remarks>
internal static class LegacyParityVisuals
{
    /// <summary>Применяет исходные шрифт диалога и системный фон элементов к явно заданному окну.</summary>
    internal static void Dialog(Window window)
    {
        ExperimentalVisualTheme.Initialize();
        window.FontFamily = new FontFamily("Microsoft Sans Serif");
        window.FontSize = 11;
        window.Background = InterfaceBrushes.Control;
        window.UseLayoutRounding = true;
        window.SnapsToDevicePixels = true;
    }

    /// <summary>Задаёт размер явной кнопки диалога по исходному контракту AddDBDoc 87×27.</summary>
    /// <remarks>The system Button template retains hover/pressed/disabled/default/focus states.
    /// No command, enabled binding, default/cancel choice, event or dialog result is changed.
    /// A minimum rather than a fixed width allows translated captions to grow. Compact
    /// directory and icon toolbar buttons deliberately use their own source dimensions.</remarks>
    internal static Button ActionButton(Button button)
    {
        button.MinWidth = Math.Max(button.MinWidth, 87);
        button.MinHeight = Math.Max(button.MinHeight, 27);
        button.Padding = new Thickness(8, 3, 8, 3);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        button.UseLayoutRounding = true;
        button.SnapsToDevicePixels = true;
        DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
        return button;
    }

    /// <summary>Сохраняет привязки названий, разрешая длинному тексту занимать несколько видимых строк.</summary>
    internal static DataTemplate WrappedCaption()
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding("."));
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        return new DataTemplate { VisualTree = text };
    }
}
