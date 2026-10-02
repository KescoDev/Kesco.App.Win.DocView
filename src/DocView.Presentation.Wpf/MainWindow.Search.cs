using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    /// <summary>Owns the saved-query warning lifetime; navigation cannot implicitly authorize omitted conditions.</summary>
    private async Task SelectSearchNodeAsync(SearchNavigationNode node)
    {
        if (closing || catalogDialog is not null || workWindow is not null || workspace.Search is not {} search) return;
        await workspace.SelectAsync(node);
        if (closing || !search.NeedsConfirmation) return;
        var review = new SearchQueryReviewWindow(search) { Owner = this }; catalogDialog = review; UpdateState();
        bool accepted;
        try { accepted = await review.CompleteAsync(); }
        finally { if (ReferenceEquals(catalogDialog, review)) catalogDialog = null; UpdateState(); }
        if (closing) return;
        if (accepted) await workspace.ConfirmSearchAsync(); else search.RejectReview();
    }
}
