using System.Windows.Automation;

internal sealed record ThumbnailStateSnapshot(bool Known, string Reason, string[] SelectedIds, double HorizontalScroll, double VerticalScroll,string AnchorId="",double AnchorOffsetY=0)
{
    // UIA screen coordinates are physical pixels. Two pixels cover rounding at fractional display scales.
    // ScrollPercent is diagnostic; preserving it alone neither proves nor disproves a stable visible anchor.
    internal const double AnchorTolerancePixels=2;
    private readonly Dictionary<string,AutomationElement> originalItems=new();
    internal static ThumbnailStateSnapshot Read(AutomationElement lane)
    {
        try
        {
            if (!lane.TryGetCurrentPattern(SelectionPattern.Pattern, out var selection))
                return new(false, "SelectionPatternUnavailable", [], 0, 0);
            var selected=((SelectionPattern)selection).Current.GetSelection();
            var ids = selected.Select(x => x.Current.AutomationId).Order().ToArray();
            if (ids.Any(string.IsNullOrWhiteSpace)) return new(false, "SelectedItemIdentityUnavailable", [], 0, 0);
            double horizontal = ScrollPattern.NoScroll, vertical = ScrollPattern.NoScroll;
            if (lane.TryGetCurrentPattern(ScrollPattern.Pattern, out var scroll))
            {
                horizontal = ((ScrollPattern)scroll).Current.HorizontalScrollPercent;
                vertical = ((ScrollPattern)scroll).Current.VerticalScrollPercent;
            }
            var bounds=lane.Current.BoundingRectangle;
            var visible=lane.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>()
                .Select(item=>new{Item=item,Bounds=item.Current.BoundingRectangle,Id=item.Current.AutomationId})
                .Where(item=>item.Id.Length>0&&item.Bounds.Width>0&&item.Bounds.Height>0&&item.Bounds.Bottom>bounds.Top&&item.Bounds.Top<bounds.Bottom&&item.Bounds.Right>bounds.Left&&item.Bounds.Left<bounds.Right)
                .OrderBy(item=>item.Bounds.Top).ThenBy(item=>item.Bounds.Left).FirstOrDefault();
            if(visible is null)return new(false,"VisibleAnchorUnavailable",ids,horizontal,vertical);
            var snapshot=new ThumbnailStateSnapshot(true,"",ids,horizontal,vertical,visible.Id,visible.Bounds.Top-bounds.Top);
            foreach(var item in selected)snapshot.originalItems[item.Current.AutomationId]=item;
            snapshot.originalItems[visible.Id]=visible.Item;
            return snapshot;
        }
        catch (Exception error) { return new(false, error.GetType().Name, [], 0, 0); }
    }
    internal bool Matches(ThumbnailStateSnapshot other) => Known && other.Known && SelectedIds.SequenceEqual(other.SelectedIds)
        && AnchorId.Length>0&&AnchorId==other.AnchorId&&Math.Abs(AnchorOffsetY-other.AnchorOffsetY)<=AnchorTolerancePixels;

    internal void Restore(AutomationElement lane)
    {
        if (!Known) throw new InvalidOperationException("UnknownThumbnailStateCannotRestore");
        if (lane.TryGetCurrentPattern(ScrollPattern.Pattern, out var initialScroll))
            ((ScrollPattern)initialScroll).SetScrollPercent(HorizontalScroll, VerticalScroll);
        var selection = (SelectionPattern)lane.GetCurrentPattern(SelectionPattern.Pattern);
        if(selection.Current.IsSelectionRequired&&SelectedIds.Length==0)throw new InvalidOperationException("RequiredSelectionCannotRestoreEmptyState");
        if (SelectedIds.Length == 0)
            foreach (var item in selection.Current.GetSelection())
                ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).RemoveFromSelection();
        for (int index = 0; index < SelectedIds.Length; index++)
        {
            var item = Realize(lane,SelectedIds[index]);
            var pattern = (SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern);
            if (index == 0) pattern.Select(); else pattern.AddToSelection();
        }
        if (lane.TryGetCurrentPattern(ScrollPattern.Pattern, out var scroll))
            ((ScrollPattern)scroll).SetScrollPercent(HorizontalScroll, VerticalScroll);
    }
    private AutomationElement Realize(AutomationElement lane,string id)
    {
        var deadline=System.Diagnostics.Stopwatch.StartNew();
        AutomationElement? item=lane.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
        if(item is null&&originalItems.TryGetValue(id,out var original)){
            try{if(original.TryGetCurrentPattern(VirtualizedItemPattern.Pattern,out var virtualized))((VirtualizedItemPattern)virtualized).Realize();item=original;}catch(ElementNotAvailableException){}
        }
        if(item is null&&lane.TryGetCurrentPattern(ItemContainerPattern.Pattern,out var container)){
            try{item=((ItemContainerPattern)container).FindItemByProperty(null,AutomationElement.AutomationIdProperty,id);
                if(item is not null&&item.TryGetCurrentPattern(VirtualizedItemPattern.Pattern,out var virtualized))((VirtualizedItemPattern)virtualized).Realize();
            }catch(InvalidOperationException){}
        }
        while(item is null&&deadline.ElapsedMilliseconds<1500){
            item=lane.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
            if(item is null)Thread.Sleep(40);
        }
        if(item is null)throw new InvalidOperationException("OriginalThumbnailSelectionUnavailableAfterBoundedRealization");
        if(item.TryGetCurrentPattern(ScrollItemPattern.Pattern,out var scrollItem))((ScrollItemPattern)scrollItem).ScrollIntoView();
        return item;
    }
    internal static int SelfTest(){
        var before=new ThumbnailStateSnapshot(true,"",["page-10"],0,20,"page-9",-7);
        if(!before.Matches(before with{VerticalScroll=80,AnchorOffsetY=-6}))throw new Exception("Changed extent with stable anchor was rejected");
        if(before.Matches(before with{AnchorId="page-11"}))throw new Exception("Equal percent hid anchor loss");
        if(before.Matches(before with{SelectedIds=["page-11"]}))throw new Exception("Selection loss hidden");
        if(before.Matches(before with{AnchorOffsetY=-3}))throw new Exception("Anchor pixel displacement hidden");
        if(before.Matches(before with{Known=false}))throw new Exception("Unknown state passed");
        Console.WriteLine("PASS stable anchor independent of scroll extent; selection/anchor displacement and unknown state refused");return 0;
    }
}
