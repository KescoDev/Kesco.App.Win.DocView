using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Wpf;

/// <summary>Прежний TitleModel: красный Arial высотой 2,5% диагонали страницы, повторяемый от левого верхнего к правому нижнему углу.</summary>
/// <remarks>Display projection only. The immutable frame/cache bytes and saved source are never changed.
/// Source-space mapping keeps the detail viewport continuous with the overview instead of repeating a new title in each crop.</remarks>
internal static class AnnulledPageImage
{
    internal static BitmapSource Apply(PageFrame frame, BitmapSource source)
    {
        if (!frame.IsAnnulled || frame.Purpose == PageRenderPurpose.Thumbnail) return source;
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawImage(source, new Rect(0, 0, frame.Width, frame.Height));
            drawing.PushClip(new RectangleGeometry(new Rect(0, 0, frame.Width, frame.Height)));
            double width = frame.Width, height = frame.Height;
            if (frame.StampView is { } view)
            {
                view.Validate(); width = view.Page.Width; height = view.Page.Height;
                var t = view.PageToFrame;
                drawing.PushTransform(new MatrixTransform(t.XX, t.XY, t.YX, t.YY, t.X, t.Y));
            }
            else drawing.PushTransform(Transform.Identity);
            double diagonal = Math.Sqrt(width * width + height * height);
            var typeface = new Typeface("Arial");
            FormattedText Text(string text, double size) => new(text, CultureInfo.GetCultureInfo("ru-RU"),
                FlowDirection.LeftToRight, typeface, size, Brushes.Red, 1);
            var sample = Text("Аннулировано ", 12);
            double fontSize = 12 * diagonal * .025 / sample.Height;
            sample = Text("Аннулировано ", fontSize);
            int count = Math.Clamp((int)Math.Ceiling(diagonal / sample.WidthIncludingTrailingWhitespace) + 1, 1, 100);
            var title = Text(string.Concat(Enumerable.Repeat("Аннулировано ", count)), fontSize);
            drawing.PushTransform(new TranslateTransform(width / 2, height / 2));
            drawing.PushTransform(new RotateTransform(Math.Atan2(height, width) * 180 / Math.PI));
            double y = -title.Height / 2;
            double correction = Math.Max(height / width, width / height);
            drawing.DrawText(title, new Point(-(diagonal / 2 + y * correction), y));
            drawing.Pop(); drawing.Pop(); drawing.Pop(); drawing.Pop();
        }
        var result = new RenderTargetBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual); result.Freeze(); return result;
    }
}
