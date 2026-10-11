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
}
