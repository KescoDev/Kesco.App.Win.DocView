using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Использует существующий изолированный декодер, не создавая нового средства отрисовки и не открывая путь из интерфейса.</summary>
public interface IIncomingPreviewRenderer
{
    /// <summary>Отрисовывает одну страницу ограниченного размера из уже удерживаемого источника точной версии; оставляет источник открытым для владельца.</summary>
    ValueTask<PageFrame> RenderAsync(IIncomingFileRead source, int pageIndex, CancellationToken token);
}
/// <summary>Общая проверка размеров и содержимого кадра для потребителей существующего контракта PageFrame.</summary>
public static class FeaturePreviewRules
{
    /// <summary>Отклоняет неверные кадры и превышение ограничений до выделения памяти WPF; не подтверждает полномочия на источник.</summary>
    public static void Validate(PageFrame frame)
    {
        if (frame is null || frame.PageCount <= 0 || frame.Width is < 1 or > PageProtocol.MaxDimension ||
            frame.Height is < 1 or > PageProtocol.MaxDimension || (long)frame.Width * frame.Height > PageProtocol.MaxPixels ||
            frame.Pixels is null || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
            throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed);
    }
}
