using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessEditingArtifactProvider
{
    /// <summary>Явно сопоставляет зафиксированное намерение преобразования Domain для закрытого вывода и просмотра; неопределённые значения не становятся Preserve.</summary>
    private static NativePixelColor NativeColor(EditingColorMode color) => color switch
    {
        EditingColorMode.Preserve => NativePixelColor.Preserve,
        EditingColorMode.Color => NativePixelColor.Color,
        EditingColorMode.Grayscale => NativePixelColor.Grayscale,
        EditingColorMode.BlackWhite => NativePixelColor.BlackWhite,
        _ => throw new ArgumentException("Invalid editing colour mode.")
    };
}
