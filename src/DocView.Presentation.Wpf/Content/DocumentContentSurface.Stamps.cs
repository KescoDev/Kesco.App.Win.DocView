using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using System.Windows;
using System.Windows.Input;

namespace DocView.Presentation.Wpf;

/// <summary>Visual-only transient stamp attachment in the ordinary image viewport.</summary>
internal sealed partial class DocumentContentSurface
{
    /// <summary>Owns one pointer visual until click/cancel; the caller owns model and finite cancellation.</summary>
    internal async Task<DocumentStampPlacementProposal?> PlaceStampAsync(DocumentStampPlacementViewModel model, PageFrame frame, CancellationToken token)
    {
        Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (closing || pointer is not null || !IsLoaded || page.ActualWidth <= 0) return null;
        using var visual = new StampPlacementVisual(model, frame, page.ActualWidth); pointer = visual;
        var owner = Window.GetWindow(this);
        void Escape(object sender, KeyEventArgs args) { if (args.Key == Key.Escape) { args.Handled = true; visual.Cancel(); } }
        if (owner is not null) owner.PreviewKeyDown += Escape;
        pageVisual.Children.Add(visual);
        try { return await visual.Completion.WaitAsync(token); }
        finally { if (owner is not null) owner.PreviewKeyDown -= Escape; visual.Cancel(); pageVisual.Children.Remove(visual); pointer = null; }
    }
}
