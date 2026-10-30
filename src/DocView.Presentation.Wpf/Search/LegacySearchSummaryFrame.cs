using System.Windows;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Search summary Fixed3D chrome, using live system brushes and owning no input or native resources.</summary>
internal sealed class LegacySearchSummaryFrame : FrameworkElement
{
    private static readonly DependencyProperty OuterShadowProperty = BrushProperty("OuterShadow");
    private static readonly DependencyProperty InnerShadowProperty = BrushProperty("InnerShadow");
    private static readonly DependencyProperty OuterLightProperty = BrushProperty("OuterLight");
    private static readonly DependencyProperty InnerLightProperty = BrushProperty("InnerLight");

    internal LegacySearchSummaryFrame()
    {
        // Dynamic resources follow system palette and high-contrast changes without static event subscriptions.
        SetResourceReference(OuterShadowProperty, SystemColors.ControlDarkBrushKey);
        SetResourceReference(InnerShadowProperty, SystemColors.ControlDarkDarkBrushKey);
        SetResourceReference(OuterLightProperty, SystemColors.ControlLightLightBrushKey);
        SetResourceReference(InnerLightProperty, SystemColors.ControlLightBrushKey);
    }

    private static DependencyProperty BrushProperty(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(LegacySearchSummaryFrame), new FrameworkPropertyMetadata(
            Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (ActualWidth < 4 || ActualHeight < 4) return;
        DrawLayer(0, (Brush)GetValue(OuterShadowProperty), (Brush)GetValue(OuterLightProperty));
        DrawLayer(1, (Brush)GetValue(InnerShadowProperty), (Brush)GetValue(InnerLightProperty));

        void DrawLayer(double inset, Brush shadow, Brush light)
        {
            double width = ActualWidth - 2 * inset, height = ActualHeight - 2 * inset;
            // Bottom and right light edges own their corners on the native sunken frame.
            context.DrawRectangle(shadow, null, new Rect(inset, inset, width, 1));
            context.DrawRectangle(shadow, null, new Rect(inset, inset, 1, height));
            context.DrawRectangle(light, null, new Rect(inset, inset + height - 1, width, 1));
            context.DrawRectangle(light, null, new Rect(inset + width - 1, inset, 1, height));
        }
    }
}
