using System.Collections.Immutable;
using System.Globalization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Общие физическая геометрия и преобразование новых заметок для допустимых растровых страниц при выводе PDF средствами формата.</summary>
/// <remarks>Only the PDF writer calls this after sealed source admission. Known XY density is required;
/// notes require isotropic density. No preview pixels, UI default DPI or EXIF transform enters
/// this projection: normalized source geometry is already captured by the editing session.</remarks>
internal static class PdfRasterPageConversion
{
    /// <summary>Преобразует полную исходную геометрию и оба края обрезки в фактические пункты формата; пользовательские отражение и поворот остаются в общем редакторе страниц.</summary>
    /// <remarks>Generated pages embed only ROI pixels but retain full source coordinate space for Keep notes,
    /// including notes outside crop (DIV-084). Mapping both edges preserves native float endpoint agreement.
    /// Full JPEG fast-path pages use exactly the same projection without a pixel decode.</remarks>
    internal static NativeOutputPage ConvertIntent(NativeOutputPage intent, NativeEditingPage converted)
    {
        var crop = intent.Crop;
        double left = crop.X / intent.Page.Width * converted.Width, right = (crop.X + crop.Width) / intent.Page.Width * converted.Width;
        double top = crop.Y / intent.Page.Height * converted.Height, bottom = (crop.Y + crop.Height) / intent.Page.Height * converted.Height;
        return intent with
        {
            Edits = ConvertEdits(intent, converted),
            Page = converted,
            Crop = new(left, top, right - left, bottom - top, crop.FlipX, crop.FlipY)
        };
    }

    /// <summary>Переносит новые заметки растра с одинаковой плотностью осей на фактическую страницу PDF без изменения физического размера шрифта и исходных метаданных.</summary>
    /// <remarks>Called only after raster admission. Actual native page extents account for PDFium float storage;
    /// both edges are mapped independently so a full-width mark stays inside that page. Stroke width remains
    /// a physical point measure. Non-square density requires an explicit anisotropic text/stroke contract.</remarks>
    internal static ImmutableArray<NativeAnnotationEdit> ConvertEdits(NativeOutputPage intent, NativeEditingPage converted)
    {
        if (intent.Edits.IsDefaultOrEmpty) return [];
        if (intent.Page.DpiX is not { } dpi || dpi <= 0 || intent.Page.DpiY != dpi) throw new UnsupportedDocumentFeaturesException();
        var edits = ImmutableArray.CreateBuilder<NativeAnnotationEdit>(intent.Edits.Length);
        // Локальный растровый просмотр следует устойчивому числовому порядку индексов слоёв Wang; сохраняем тот же порядок наложения в PDF.
        foreach (var edit in intent.Edits.OrderBy(edit => int.TryParse(edit.IndexLabel, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ? index : int.MaxValue))
        {
            edit.Validate(); var bounds = edit.Bounds;
            if (edit.SourceOrdinal is not null || bounds.X < 0 || bounds.Y < 0 || bounds.X + bounds.Width > intent.Page.Width ||
                bounds.Y + bounds.Height > intent.Page.Height) throw new UnsupportedDocumentFeaturesException();
            double left = bounds.X / intent.Page.Width * converted.Width, right = (bounds.X + bounds.Width) / intent.Page.Width * converted.Width;
            double top = bounds.Y / intent.Page.Height * converted.Height, bottom = (bounds.Y + bounds.Height) / intent.Page.Height * converted.Height;
            var convertedEdit = edit with { Bounds = new(left, top, right - left, bottom - top), Style = edit.Style with { LineWidth = edit.Style.LineWidth * 72 / dpi } };
            convertedEdit.Validate(); edits.Add(convertedEdit);
        }
        return edits.MoveToImmutable();
    }

    /// <summary>Пункты PDF в объявленной ориентации без произвольного запасного разрешения и растеризации источника.</summary>
    internal static (double Width, double Height) PhysicalSize(NativeEditingPage page)
    {
        if (page.DpiX is not { } x || page.DpiY is not { } y) throw new UnsupportedDocumentFeaturesException();
        double width = page.Width * 72 / x, height = page.Height * 72 / y;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width is <= 0 or > 200000 || height is <= 0 or > 200000)
            throw new UnsupportedDocumentFeaturesException();
        return (width, height);
    }
}
