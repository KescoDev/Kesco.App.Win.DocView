using DocView.Application;
using DocView.Presentation.Core;
using System.ComponentModel;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentContentSurface
{
    private readonly List<IDisposable> waitBindings = [];
    private DatabaseWaitCursor.PanelRegistration viewerWait = null!, thumbnailsWait = null!, browserWait = null!;
    private ViewportThumbnailViewModel? boundThumbnailWait;
    private IDisposable? thumbnailWaitBinding;
    private void InitializeWaitPanels()
    {
        viewerWait = DatabaseWaitCursor.RegisterPanel(scroll, "Content");
        thumbnailsWait = DatabaseWaitCursor.RegisterPanel(thumbnails, "Thumbnails");
        browserWait = DatabaseWaitCursor.RegisterPanel(web, "Browser");
        waitBindings.Add(viewerWait.Bind(preview, "Content"));
        waitBindings.Add(thumbnailsWait.Bind(preview, "Thumbnails"));
        waitBindings.Add(browserWait.Bind(preview, "Browser"));
        if (electronic is not null) waitBindings.Add(browserWait.Bind(electronic, "Browser"));
    }
    private void UpdateWaitPanels()
    {
        if (!ReferenceEquals(boundThumbnailWait, preview.Thumbnails))
        {
            if (boundThumbnailWait is not null) boundThumbnailWait.PropertyChanged -= ThumbnailWaitChanged;
            thumbnailWaitBinding?.Dispose(); boundThumbnailWait = preview.Thumbnails;
            if (boundThumbnailWait is not null)
            { thumbnailWaitBinding = thumbnailsWait.Bind(boundThumbnailWait, "Thumbnails"); boundThumbnailWait.PropertyChanged += ThumbnailWaitChanged; }
        }
        thumbnailsWait.SetLoading(boundThumbnailWait?.IsBusy == true);
        viewerWait.SetLoading(preview.IsBusy || preview.IsContentBusy || preview.IsDetailPending);
        browserWait.SetLoading(electronic?.IsLoading == true);
    }
    private void ThumbnailWaitChanged(object? sender, PropertyChangedEventArgs args)
    { if (!closing && args.PropertyName == nameof(ViewportThumbnailViewModel.IsBusy)) thumbnailsWait.SetLoading(boundThumbnailWait?.IsBusy == true); }
    private void DisposeWaitPanels()
    {
        if (boundThumbnailWait is not null) boundThumbnailWait.PropertyChanged -= ThumbnailWaitChanged;
        thumbnailWaitBinding?.Dispose();
        foreach (var binding in waitBindings) binding.Dispose(); waitBindings.Clear();
        viewerWait.Dispose(); thumbnailsWait.Dispose(); browserWait.Dispose();
    }
}
