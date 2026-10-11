using System.Windows.Automation;

internal sealed record ThumbnailStateSnapshot(bool Known, string Reason, string[] SelectedIds, double HorizontalScroll, double VerticalScroll)
{
    internal static ThumbnailStateSnapshot Read(AutomationElement lane)
    {
        try
        {
            if (!lane.TryGetCurrentPattern(SelectionPattern.Pattern, out var selection))
                return new(false, "SelectionPatternUnavailable", [], 0, 0);
            var ids = ((SelectionPattern)selection).Current.GetSelection().Select(x => x.Current.AutomationId).Order().ToArray();
            if (ids.Any(string.IsNullOrWhiteSpace)) return new(false, "SelectedItemIdentityUnavailable", [], 0, 0);
            double horizontal = ScrollPattern.NoScroll, vertical = ScrollPattern.NoScroll;
            if (lane.TryGetCurrentPattern(ScrollPattern.Pattern, out var scroll))
            {
                horizontal = ((ScrollPattern)scroll).Current.HorizontalScrollPercent;
                vertical = ((ScrollPattern)scroll).Current.VerticalScrollPercent;
            }
            return new(true, "", ids, horizontal, vertical);
        }
        catch (Exception error) { return new(false, error.GetType().Name, [], 0, 0); }
    }
    internal bool Matches(ThumbnailStateSnapshot other) => Known && other.Known && SelectedIds.SequenceEqual(other.SelectedIds)
        && Math.Abs(HorizontalScroll - other.HorizontalScroll) < .001 && Math.Abs(VerticalScroll - other.VerticalScroll) < .001;

    internal void Restore(AutomationElement lane)
    {
        if (!Known) throw new InvalidOperationException("UnknownThumbnailStateCannotRestore");
        var selection = (SelectionPattern)lane.GetCurrentPattern(SelectionPattern.Pattern);
        if (SelectedIds.Length == 0)
            foreach (var item in selection.Current.GetSelection())
                ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).RemoveFromSelection();
        for (int index = 0; index < SelectedIds.Length; index++)
        {
            var item = lane.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, SelectedIds[index]))
                ?? throw new InvalidOperationException("OriginalThumbnailSelectionUnavailable");
            var pattern = (SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern);
            if (index == 0) pattern.Select(); else pattern.AddToSelection();
        }
        if (lane.TryGetCurrentPattern(ScrollPattern.Pattern, out var scroll))
            ((ScrollPattern)scroll).SetScrollPercent(HorizontalScroll, VerticalScroll);
    }
}
