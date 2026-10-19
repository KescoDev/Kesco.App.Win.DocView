namespace DocView.Imaging.Contracts;

/// <summary>Явный цветовой режим закрытого рабочего процесса, независимый от оформления аннотаций и видимости просмотрщика.</summary>
/// <remarks>Preserve/Color retain source colours and precision. Grayscale/BlackWhite request an explicit
/// conversion; unsupported colour management, transparency or document formats must fail before publication.</remarks>
public enum NativePixelColor
{
    /// <summary>Сохранить проверенное исходное представление.</summary>
    Preserve,
    /// <summary>Восстановить исходные цвета; для монохромного оригинала цветовая информация не выдумывается.</summary>
    Color,
    /// <summary>Преобразовать исходные отсчёты в беззнаковую восьмибитную яркость общей целочисленной формулой.</summary>
    Grayscale,
    /// <summary>Преобразовать общую яркость в один бит с белым от 128 включительно; без скрытого рассеивания ошибки.</summary>
    BlackWhite
}
