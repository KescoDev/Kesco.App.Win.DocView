using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Consumer of the existing isolated decoder, never a new renderer or UI-path open.</summary>
public interface IIncomingPreviewRenderer
{
    /// <summary>Renders one bounded page from an already owned exact read hold; leaves the source open for its owner.</summary>
    ValueTask<PageFrame> RenderAsync(IIncomingFileRead source, int pageIndex, CancellationToken token);
}
/// <summary>Shared bounded frame validation for new feature consumers of the existing PageFrame contract.</summary>
public static class FeaturePreviewRules
{
    /// <summary>Rejects malformed/unbounded frames before WPF allocation; does not prove source authorization.</summary>
    public static void Validate(PageFrame frame)
    {
        if (frame is null || frame.PageCount <= 0 || frame.Width is < 1 or > PageProtocol.MaxDimension ||
            frame.Height is < 1 or > PageProtocol.MaxDimension || (long)frame.Width * frame.Height > PageProtocol.MaxPixels ||
            frame.Pixels is null || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
            throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed);
    }
}
