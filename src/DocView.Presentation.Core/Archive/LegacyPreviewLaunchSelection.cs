using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Применяет исходную страницу от единицы и выбор изображения по умолчанию или явно через существующую защиту просмотра.</summary>
public static class LegacyPreviewLaunchSelection
{
    /// <summary>Без подмены документа и контекста или контрольной точки изменённого черновика; фактические ошибки чтения и перехода остаются отказами.</summary>
    public static async Task ApplyAsync(PreviewViewModel preview, int? imageId, int page, CancellationToken token)
    {
        if (page <= 0 || imageId is <= 0 and not -2) throw new LegacyLaunchException("LaunchSelectionInvalid");
        var variants = preview.Variants;
        var variant = imageId is > 0 ? variants.FirstOrDefault(value => value.Key == new DocumentContentKey(ContentVariantKind.Image, imageId.Value))
            : variants.FirstOrDefault(value => value.IsMain) ?? variants.FirstOrDefault(value => value.Key.Kind == ContentVariantKind.ElectronicData) ?? variants.FirstOrDefault();
        if (variant is null) throw new LegacyLaunchException("LaunchRenditionUnavailable");
        if (variant.Image is { Pages: > 0 } metadata && page > metadata.Pages || variant.Key.Kind == ContentVariantKind.ElectronicData && page != 1)
            throw new LegacyLaunchException("LaunchPageUnavailable");
        await preview.SelectVariantAsync(variant.Key, token);
        token.ThrowIfCancellationRequested();
        if (preview.SelectedVariant != variant.Key) throw new LegacyLaunchException("LaunchRenditionTransitionRefused");
        if (variant.Key.Kind == ContentVariantKind.ElectronicData)
        {
            if (page != 1) throw new LegacyLaunchException("LaunchElectronicFormPageUnavailable");
            return;
        }
        if (preview.Frame is not { } frame || page > frame.PageCount) throw new LegacyLaunchException("LaunchPageUnavailable");
        await preview.GoToPageAsync(page.ToString(System.Globalization.CultureInfo.InvariantCulture));
        token.ThrowIfCancellationRequested();
        if (preview.PageIndex != page - 1 || preview.SelectedVariant != variant.Key) throw new LegacyLaunchException("LaunchPageTransitionRefused");
    }
}
