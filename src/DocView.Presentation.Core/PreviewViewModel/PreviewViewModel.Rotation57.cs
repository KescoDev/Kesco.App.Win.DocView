namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    /// <summary>Changes only viewport orientation. The existing load owner retains cancellation, cache and render policy.</summary>
    public Task RotateLeftAsync() => RotateRequestedPageAsync(-1);
}
