using System.Globalization;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Только визуальное отображение прежних плиток; не меняет порядок модели содержимого и идентификатор выбранного варианта.</summary>
internal static class VariantPresentation57
{
    internal static DocumentVariantChoice[] Order(IEnumerable<DocumentVariantChoice> choices) => choices
        .OrderBy(x => x.Variant.Image is null).ThenByDescending(x => x.Variant.Image?.SavedAt).ThenBy(x => x.Variant.Key.Value).ToArray();
    internal static string Caption(DocumentVariantChoice choice) => choice.Variant.Image is { } image
        ? image.SavedAt == default ? "—" : image.SavedAt.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : "Эл.форма";
    internal static int Icon(DocumentVariantChoice choice)
    {
        var variant = choice.Variant;
        return variant.Image is not { } image ? 8 : image.IsPrinted ? (variant.IsMain ? 1 : 0) + (image.HasOriginal ? 2 : 0) + 4 :
            string.Equals(image.Format.TrimStart('.'), "pdf", StringComparison.OrdinalIgnoreCase) ? (variant.IsMain ? 18 : 17) + (image.HasOriginal ? 2 : 0) :
            (variant.IsMain ? 1 : 0) + (image.HasOriginal ? 2 : 0);
    }
}
