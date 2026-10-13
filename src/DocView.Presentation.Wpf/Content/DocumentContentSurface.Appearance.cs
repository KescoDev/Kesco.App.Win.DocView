using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentContentSurface
{
    /// <summary>Opt-in decoration of the main window's existing viewer, without replacing its controls or loading content.</summary>
    internal void ApplyExperimentalAppearance()
    {
        ExperimentalVisualTheme.Paint(this, BackgroundProperty, ExperimentalVisualTheme.Canvas);
        TextElement.SetFontFamily(this, new System.Windows.Media.FontFamily("Segoe UI")); TextElement.SetFontSize(this, 12);
        ExperimentalVisualTheme.StyleSurface(variants);
        ExperimentalVisualTheme.Paint(scroll, Control.BackgroundProperty, ExperimentalVisualTheme.Canvas);
        ExperimentalVisualTheme.Paint(thumbnailSplitter, Control.BackgroundProperty, ExperimentalVisualTheme.Canvas);
        foreach (var divider in contentLayout.Children.OfType<GridSplitter>())
            ExperimentalVisualTheme.Paint(divider, Control.BackgroundProperty, ExperimentalVisualTheme.Canvas);
        thumbnails.ApplyExperimentalAppearance();
        if (signatures is not null)
        {
            ExperimentalVisualTheme.Paint(signatures, Border.BackgroundProperty, ExperimentalVisualTheme.Surface);
            ExperimentalVisualTheme.Paint(signatures, Border.BorderBrushProperty, ExperimentalVisualTheme.Border);
        }
        foreach (var button in commands)
        {
            if (System.Windows.Automation.AutomationProperties.GetAutomationId(button) is not ("Preview.Previous" or "Preview.Next" or "Preview.First" or "Preview.Last")) continue;
            button.SetValue(ExperimentalVisualTheme.StableProperty, true);
            button.ClearValue(Control.ForegroundProperty);
            button.Template = ExperimentalVisualTheme.ButtonTemplate();
        }
    }
}
