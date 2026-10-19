using System.Globalization;

namespace DocView.Domain;

/// <summary>Прежний постоянный порядок слоёв по знаковому индексу с однозначным выделением новых слоёв, сохраняемым после сохранения и открытия.</summary>
/// <remarks>Used by portable editor visibility/hit testing and the single-consumer add action. Original
/// labels remain untouched; invalid/max indices share the final stable bucket. The native adapter uses this
/// same numeric interpretation. Layer order is not author/access permission and retains no pixels/resources.</remarks>
public static class EditingAnnotationOrder
{
    /// <summary>Разбирает зафиксированную подпись; отсутствующие и неверные исходные значения остаются в последней устойчивой группе слоёв.</summary>
    public static int Index(string? label) => int.TryParse(label, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
        ? index : int.MaxValue;

    /// <summary>Возвращает отложенную устойчивую последовательность слоёв от задних к передним; для исходного поиска попадания используется обратный порядок.</summary>
    public static IOrderedEnumerable<EditingAnnotation> BackToFront(IEnumerable<EditingAnnotation> source)
    {
        ArgumentNullException.ThrowIfNull(source); return source.OrderBy(mark => Index(mark.IndexLabel));
    }

    /// <summary>Выделяет подпись одного нового добавленного слоя без перенумерации оригиналов и переполнения; вызывающая сторона сохраняет её в действии добавления.</summary>
    /// <remarks>The owning Domain graph passes all current marks including soft-removed ones. The max bucket
    /// still works when exhausted: stable append puts this new layer above existing tied/invalid layers.</remarks>
    internal static string Next(IEnumerable<EditingAnnotation> current)
    {
        int maximum = 0;
        foreach (var mark in current) maximum = Math.Max(maximum, Index(mark.IndexLabel));
        return (maximum == int.MaxValue ? maximum : maximum + 1).ToString(CultureInfo.InvariantCulture);
    }
}
