using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Изолированная техническая композиция уже разрешённого кадра страницы и последовательных оформлений штампов.</summary>
/// <remarks>Caller owns/awaits the task, immutable base frame, source coordinate space and cancellable producer.
/// Producer yields exactly layerCount in display order and retains each immutable buffer until it advances.
/// Adapter starts enumeration only after bounded admission and propagates cancellation to every read. The new
/// result transfers to caller without base-only cache evidence. Authority/revision checks and stale-result
/// suppression remain the Application/view owner responsibility; no signature mutation is performed.</remarks>
public interface IStampPageCompositor
{
    /// <summary>Выполняет композицию вне потока интерфейса с конечным сроком процесса и ограниченными ресурсами кадра и источников.</summary>
    Task<PageFrame> ComposeStampsAsync(PageFrame frame, StampPageSpace page, AnnotationRasterTransform pageToFrame,
        int layerCount, IAsyncEnumerable<EncodedStampLayer> layers, CancellationToken token);
}
