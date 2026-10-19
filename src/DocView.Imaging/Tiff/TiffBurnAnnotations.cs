using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Одна оболочка Wang и зафиксированное намерение правок рабочего процесса для явного включения слоёв в плиточный TIFF, включая новые растровые заметки, независимо от видимости окна.</summary>
/// <remarks>Created once per selected page in admission and once in writing, never retained document-wide.
/// Rasterizer borrows each transient decoded DIB; no native resource is retained between draws. Admission
/// validates visible source capabilities on a clipped one-pixel surface before file creation. Drawing uses
/// the same source coordinates at every tile boundary. Source/draft and output publication belong to caller.</remarks>
internal sealed class TiffBurnAnnotations
{
    private readonly WangAnnotationValues values;
    private readonly NativeOutputPage page;
    private readonly AnnotationRenderPlan layers;
    private readonly IAnnotationRasterizer rasterizer;
    private readonly AnnotationRasterTransform map;

    internal TiffBurnAnnotations(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory,
        NativeOutputPage page, NativeOutputPlan plan, IAnnotationRasterizer? rasterizer, CancellationToken token)
        : this(ReadTag(source, directory), source.Guard.Name, page, plan, rasterizer, token) { }

    /// <summary>Собирает только новые локальные растровые слои; отсутствие исходных аннотаций не создаёт исходные номера и угаданную кодировку текста.</summary>
    internal static TiffBurnAnnotations ForRaster(NativeOutputPage page, NativeOutputPlan plan,
        IAnnotationRasterizer? rasterizer, CancellationToken token)
    {
        if (page.Page.Raster?.Orientation != 1 || !page.RemovedOrdinals.IsDefaultOrEmpty ||
            !page.Edits.IsDefault && page.Edits.Any(edit => edit.SourceOrdinal is not null)) throw new UnsupportedDocumentFeaturesException();
        return new([], plan.Sources[page.Source].FilePath, page, plan, rasterizer, token);
    }

    /// <summary>Заимствует зафиксированное намерение страницы и владеет одной исходной оболочкой; механизм и срок жизни файла остаются у рабочего процесса.</summary>
    private TiffBurnAnnotations(byte[] data, string sourcePath, NativeOutputPage page, NativeOutputPlan plan,
        IAnnotationRasterizer? rasterizer, CancellationToken token)
    {
        this.page = page;
        this.rasterizer = rasterizer ?? throw new UnsupportedDocumentFeaturesException();
        if ((page.Page.Tiff?.Orientation ?? page.Page.Raster?.Orientation) != 1 || page.HasModifiedLayers && page.Edits.IsDefaultOrEmpty)
            throw new UnsupportedDocumentFeaturesException();
        values = WangAnnotationValueReader.Read(WangAnnotationEnvelope.TakeOwnership(data), plan.SourceCodePage ?? 0, token);
        // Этот закрытый план не пересекает межпроцессное взаимодействие просмотра и не содержит его фильтра. Запрос хранит
        // только исходные сведения; фактическое разрешение вывода отдельно проверил владелец Application.
        layers = new(new(sourcePath, page.Page.SourcePageIndex, 1, 1, SourceCodePage: plan.SourceCodePage),
            page.HasModifiedLayers, page.Edits, page.RemovedOrdinals);
        int width = (int)((page.QuarterTurns & 1) == 0 ? page.Crop.Width : page.Crop.Height);
        int height = (int)((page.QuarterTurns & 1) == 0 ? page.Crop.Height : page.Crop.Width);
        map = AnnotationPageGeometry.Map(page.Crop, page.QuarterTurns, width, height);
    }

    /// <summary>Загружает не более одних ограниченных данных Wang из уже проверенной директории TIFF.</summary>
    private static byte[] ReadTag(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory)
    {
        var tag = directory.Tags.SingleOrDefault(value => value.Number == 32932);
        byte[] data = tag is null ? [] : new byte[checked((int)tag.Bytes)];
        if (tag is not null) ClassicTiffOutputSource.ReadAt(source.Guard, tag.Position, data);
        return data;
    }

    /// <summary>Проверяет все возможности сохранённых примитивов, шрифтов и DIB, видимых в обрезке, без выделения полной страницы и выдачи пикселей.</summary>
    internal void Preflight(CancellationToken token)
    {
        var bounds = new NativeAnnotationBounds(page.Crop.X, page.Crop.Y, page.Crop.Width, page.Crop.Height);
        Draw(new(1, 1, 1, [0, 0, 0, 255], 0), new(map, bounds, page.Page.DpiX, page.Page.DpiY), token);
    }

    /// <summary>Меняет одну исключительную непрозрачную плитку; фильтрация и правила вывода не выводятся из состояния окна.</summary>
    internal void DrawTile(PageFrame frame, int left, int top, int columns, int rows, CancellationToken token)
    {
        double determinant = map.XX * map.YY - map.XY * map.YX;
        (double X, double Y) Inverse(double x, double y)
        {
            x -= map.X; y -= map.Y;
            return ((map.YY * x - map.YX * y) / determinant, (-map.XY * x + map.XX * y) / determinant);
        }
        var first = Inverse(left, top); var last = Inverse(left + columns, top + rows);
        var visible = new NativeAnnotationBounds(Math.Min(first.X, last.X), Math.Min(first.Y, last.Y),
            Math.Abs(last.X - first.X), Math.Abs(last.Y - first.Y));
        var tileMap = map with { X = map.X - left, Y = map.Y - top };
        Draw(frame, new(tileMap, visible, page.Page.DpiX, page.Page.DpiY), token);
    }

    private void Draw(PageFrame frame, AnnotationRasterViewport viewport, CancellationToken token) =>
        rasterizer.Draw(frame, viewport, CheckedLayers(viewport.VisibleBounds, token), token);

    /// <summary>Неизвестные ветви просмотра без фигуры не должны превращаться в успешное необратимое включение непрозрачного оригинала в растр.</summary>
    private IEnumerable<AnnotationRasterLayer> CheckedLayers(NativeAnnotationBounds visible, CancellationToken token)
    {
        foreach (var layer in WangAnnotationRasterSource.Layers(values, visible, layers, (int)page.Page.Width, (int)page.Page.Height, token))
        {
            if (layer.Kind == 0) throw new UnsupportedDocumentFeaturesException();
            yield return layer;
        }
    }
}
