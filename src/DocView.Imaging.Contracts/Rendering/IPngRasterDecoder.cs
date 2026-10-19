namespace DocView.Imaging.Contracts;

/// <summary>Декодирование пикселей средствами формата внутри рабочего процесса после управляемой проверки контейнера PNG и геометрии.</summary>
/// <remarks>Used by the stamp decoder. Borrows immutable encoded memory until return and transfers one
/// top-down straight-alpha BGRA array to the caller. No density inference, color-key policy, filesystem,
/// UI or DB access. The parent process owns the native-call deadline; cancellation is checked around it.</remarks>
public interface IPngRasterDecoder
{
    /// <summary>Декодирует полный статический PNG в точные ранее проверенные размеры; неполный результат является ошибкой.</summary>
    AnnotationRasterImage Decode(ReadOnlyMemory<byte> encoded, int width, int height, CancellationToken token);
}
