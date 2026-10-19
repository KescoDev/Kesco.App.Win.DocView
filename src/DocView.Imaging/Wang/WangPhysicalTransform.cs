using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Применяет физическую геометрию страницы к сохранённым полям отметок Wang без удаления пересекающих границу и выходящих за страницу слоёв.</summary>
/// <remarks>WangNativeOutput calls this after authoring patches and before its one final bounded tag assembly.
/// Only original orientation=1 and verified shape/text/image semantics are admitted. Original records,
/// codepage/text/font/time/reserved/density values remain unchanged; crop visibility is not data removal.
/// Native sample writing and independent tag-hash reopen remain the caller's responsibility. No pixels,
/// native handles, clocks, paths or permission decisions are owned here.</remarks>
internal static class WangPhysicalTransform
{
    /// <summary>Однократно расширяет существующие правки и список новых отметок; неизвестная геометрия отклоняется до создания выходного файла.</summary>
    internal static void Apply(WangAnnotationValues values, Dictionary<int, WangAnnotationPatch> patches,
        List<WangNewAnnotationMark> added, NativeOutputPage page, CancellationToken token)
    {
        if (!TiffPhysicalPageEncoder.GeometryChanged(page)) return;
        if ((page.Page.Tiff?.Orientation ?? page.Page.Raster?.Orientation) != 1 || values.Issues.Length != 0 || values.Original.Issue != WangAnnotationEnvelopeIssue.None)
            throw new UnsupportedDocumentFeaturesException();
        var removed = page.RemovedOrdinals.IsDefault ? [] : page.RemovedOrdinals.ToHashSet();
        foreach (var mark in values.Marks)
        {
            token.ThrowIfCancellationRequested(); if (removed.Contains(mark.Ordinal)) continue;
            if (mark.Attributes is null || mark.Issues.Length != 0) throw new UnsupportedDocumentFeaturesException();
            var patch = patches.GetValueOrDefault(mark.Ordinal) ?? new();
            var attributes = patch.Attributes ?? mark.Attributes;
            var text = patch.Text ?? mark.Text; var rotation = patch.Rotation ?? mark.Rotation;
            var transformed = Transform(attributes, text, rotation, mark.NamedRecords.Any(record => record.Name == "OiDIB"), page);
            patches[mark.Ordinal] = patch with
            {
                Attributes = transformed.Attributes == mark.Attributes ? null : transformed.Attributes,
                Rotation = transformed.Rotation == mark.Rotation ? null : transformed.Rotation
            };
        }
        for (int index = 0; index < added.Count; index++)
        {
            token.ThrowIfCancellationRequested(); var mark = added[index];
            var transformed = Transform(mark.Attributes, mark.Text, mark.Rotation, hasDib: false, page);
            added[index] = mark with { Attributes = transformed.Attributes, Rotation = transformed.Rotation };
        }
    }

    /// <summary>Преобразует весь прямоугольник и объединяет ориентацию отметки D4, сохраняя точки и шрифты вместо пересоздания оформления.</summary>
    private static (WangMarkAttributes Attributes, WangMarkRotation? Rotation) Transform(WangMarkAttributes attributes,
        WangMarkText? text, WangMarkRotation? rotation, bool hasDib, NativeOutputPage page)
    {
        if (attributes.Kind is not (1 or 2 or 5 or 6 or 7 or 10) || attributes.Bounds.Right <= attributes.Bounds.Left ||
            attributes.Bounds.Bottom <= attributes.Bounds.Top || rotation is { Rotation: < 1 or > 8 })
            throw new UnsupportedDocumentFeaturesException();
        bool textKind = attributes.Kind is 7 or 10;
        if (textKind && (text?.Value is null || attributes.Font.Height <= 0 || string.IsNullOrEmpty(attributes.Font.Face)))
            throw new UnsupportedDocumentFeaturesException();
        // Четверть оборота меняет местами оси разрешения TIFF. Не компенсируем это незаметным изменением
        // целочисленного шрифта в пунктах или объявлением недоказанной точности при неизвестном либо несимметричном физическом разрешении.
        if (textKind && !string.IsNullOrEmpty(text!.Value) && page.QuarterTurns % 2 != 0 &&
            (page.Page.DpiX is not > 0 || page.Page.DpiY is not > 0 || page.Page.DpiX != page.Page.DpiY))
            throw new UnsupportedDocumentFeaturesException();
        var old = attributes.Bounds;
        var a = PagePoint(old.Left, old.Top, page); var b = PagePoint(old.Right, old.Top, page);
        var c = PagePoint(old.Left, old.Bottom, page); var d = PagePoint(old.Right, old.Bottom, page);
        var bounds = new WangMarkBounds(Integer(Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X))),
            Integer(Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y))),
            Integer(Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X))), Integer(Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y))));
        int combined = Compose(old, bounds, rotation?.Rotation ?? 1, page);
        if (attributes.Kind is 5 or 6)
        {
            // Обычные прямоугольники симметричны по ориентации. Прикреплённый исходный DIB потребовал бы
            // собственного представимого локального поворота; у этого вида записи нет проверенного содержимого поворота.
            if (hasDib && combined != 1) throw new UnsupportedDocumentFeaturesException();
            if (rotation is not null) throw new UnsupportedDocumentFeaturesException();
        }
        else if (rotation is null)
        {
            if (combined != 1) throw new UnsupportedDocumentFeaturesException();
        }
        else rotation = rotation with { Rotation = combined };
        return (attributes with { Bounds = bounds }, rotation);
    }

    /// <summary>Находит точную совмещённую целочисленную симметрию по трём соответствиям исходных краёв без неоднозначной арифметики RotateFlip.</summary>
    private static int Compose(WangMarkBounds old, WangMarkBounds bounds, int original, NativeOutputPage page)
    {
        double oldWidth = (double)old.Right - old.Left, oldHeight = (double)old.Bottom - old.Top;
        double localWidth = (original - 1) % 2 == 0 ? oldWidth : oldHeight, localHeight = (original - 1) % 2 == 0 ? oldHeight : oldWidth;
        (double X, double Y) Expected(double x, double y)
        {
            var local = MarkPoint(x, y, localWidth, localHeight, original);
            var mapped = PagePoint(old.Left + local.X, old.Top + local.Y, page);
            return (mapped.X - bounds.Left, mapped.Y - bounds.Top);
        }
        var origin = Expected(0, 0); var xAxis = Expected(localWidth, 0); var yAxis = Expected(0, localHeight);
        double width = (double)bounds.Right - bounds.Left, height = (double)bounds.Bottom - bounds.Top;
        for (int candidate = 1; candidate <= 8; candidate++)
        {
            double candidateWidth = (candidate - 1) % 2 == 0 ? width : height, candidateHeight = (candidate - 1) % 2 == 0 ? height : width;
            if (candidateWidth == localWidth && candidateHeight == localHeight &&
                MarkPoint(0, 0, localWidth, localHeight, candidate) == origin &&
                MarkPoint(localWidth, 0, localWidth, localHeight, candidate) == xAxis &&
                MarkPoint(0, localHeight, localWidth, localHeight, candidate) == yAxis) return candidate;
        }
        throw new UnsupportedDocumentFeaturesException();
    }

    /// <summary>Прежний локальный поворот отметки, затем отражение X; выходные размеры зависят от чётности четвертей оборота.</summary>
    private static (double X, double Y) MarkPoint(double x, double y, double width, double height, int rotation)
    {
        int turns = (rotation - 1) & 3;
        (x, y) = turns switch { 1 => (height - y, x), 2 => (width - x, height - y), 3 => (y, width - x), _ => (x, y) };
        if (rotation > 4) x = (turns % 2 == 0 ? width : height) - x;
        return (x, y);
    }

    /// <summary>Физическая обрезка, отражения исходных осей, затем поворот редактора; знаковые позиции краёв вне страницы сохраняют смысл.</summary>
    private static (double X, double Y) PagePoint(double x, double y, NativeOutputPage page)
    {
        x -= page.Crop.X; y -= page.Crop.Y;
        if (page.Crop.FlipX) x = page.Crop.Width - x; if (page.Crop.FlipY) y = page.Crop.Height - y;
        return page.QuarterTurns switch
        { 1 => (page.Crop.Height - y, x), 2 => (page.Crop.Width - x, page.Crop.Height - y), 3 => (y, page.Crop.Width - x), _ => (x, y) };
    }
    private static int Integer(double value) => double.IsFinite(value) && value >= int.MinValue && value <= int.MaxValue && value == Math.Truncate(value)
        ? (int)value : throw new UnsupportedDocumentFeaturesException();
}
