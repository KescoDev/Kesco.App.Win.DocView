using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Исходные настройки диалога прежней системы и чистое сопоставление толщины исходной сетке без рисования и владения шрифтами компьютера.</summary>
public sealed partial class EditorAnnotationDialogViewModel
{
    /// <summary>Сохраняет четыре исходные настройки панели инструментов, включая физический размер Arial и отдельные цвета текста и фона.</summary>
    private static EditingAnnotationStyle Defaults(EditingAnnotationKind kind, EditingPageGeometry geometry, EditingRectangle bounds)
    {
        if (kind is not (EditingAnnotationKind.Marker or EditingAnnotationKind.Frame or EditingAnnotationKind.Text or EditingAnnotationKind.Note))
            throw new ArgumentException("Unsupported annotation dialog kind.", nameof(kind));
        double width = 0;
        if (kind is EditingAnnotationKind.Frame or EditingAnnotationKind.Note)
        {
            var (length, unit) = ThicknessGrid(geometry, bounds);
            width = SourceWidth(kind == EditingAnnotationKind.Frame ? 0 : 5, length, unit);
        }
        return kind switch
        {
            EditingAnnotationKind.Marker => new(0x32FFFF00u, 0),
            EditingAnnotationKind.Frame => new(0x80FF0000u, 0, width),
            EditingAnnotationKind.Text => new(0, 0xFF000000u, Font: new("Arial", 12)),
            _ => new(0x80FFFF00u, 0xFF000000u, width, new("Arial", 12))
        };
    }
    /// <summary>Использует полную исходную сетку прежней системы, а не пиксели области просмотра, размер запроса отрисовки или предполагаемое физическое DPI.</summary>
    /// <remarks>PDF grid edges may have unequal rounding scales, so bounds use both actual grid dimensions;
    /// scalar stroke width converts back to native points using the selected physical PDF render DPI.</remarks>
    private static (double BasePixels, double SourceUnitsPerPixel) ThicknessGrid(EditingPageGeometry geometry, EditingRectangle bounds)
    {
        if (geometry.Space == EditingCoordinateSpace.Pixels) return (Math.Min(bounds.Width, bounds.Height), 1);
        var grid = StampGeometry.PdfPageSpace(geometry.Width, geometry.Height);
        double length = Math.Min(bounds.Width * grid.Width / geometry.Width, bounds.Height * grid.Height / geometry.Height);
        if (!double.IsFinite(length) || length <= 0) throw new ArgumentException("Invalid annotation width grid.");
        return (length, 72.0 / grid.DpiX);
    }
    /// <summary>Целочисленная исходная толщина прежней системы с минимумом в два пикселя независимо от масштаба отображения и компоновки диалога.</summary>
    private static double SourceWidth(int relative, double basePixels, double sourceUnitsPerPixel) =>
        Math.Max(2, Math.Floor(relative * basePixels / 1000)) * sourceUnitsPerPixel;
}
