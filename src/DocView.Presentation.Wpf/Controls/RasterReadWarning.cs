using DocView.Imaging.Contracts;

namespace DocView.Presentation.Wpf;

internal static class RasterReadWarning
{
    internal static string For(PageFrame? frame) => frame?.HasMissingRasterBlocks == true
        ? "Страница прочитана частично: отсутствующие участки TIFF показаны белым. Оригинал не изменён."
        : "";
}
