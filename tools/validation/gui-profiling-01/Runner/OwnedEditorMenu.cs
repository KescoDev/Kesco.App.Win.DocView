using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

// Opens the real WPF menu. No reflection, model commands or invisible toolbar fallback.
internal sealed class OwnedEditorMenu(Process owner,long start,AutomationElement editor,Action<object> receipt,Func<AutomationElement,Task>? fixtureOpen=null,Func<Task>? fixtureClose=null)
{
    readonly IntPtr window=new(editor.Current.NativeWindowHandle);
    string? openedId;
    internal async Task Open(string surface)
    {
        if(surface is not ("Page" or "Thumbnail"))throw new ArgumentException("UnknownMenuSurface");
        await Close();
        CheckOwner();var id=surface=="Page"?"Editor.Page":"Editor.Thumbnails";
        var target=editor.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id))??throw new InvalidOperationException("MenuTargetMissing:"+id);
        CheckElement(target);
        openedId=surface=="Page"?"Editor.PageMenu":"Editor.ThumbnailMenu";
        try{
        if(fixtureOpen is not null){
            if(owner.Id!=Environment.ProcessId||fixtureClose is null)throw new InvalidOperationException("FixtureHooksCannotTargetProductProcess");
            await fixtureOpen(target);
        }else{
        using var elevation=new OwnedWindowElevation(owner,start,window);
        receipt(new{Phase="Admission",MenuSurface=surface,ExpectedHwnd=window.ToInt64(),Foreground=NativeWindows.Foreground().ToInt64(),OwnerPid=owner.Id,OwnerStart=start,Session=owner.SessionId});
        NativeWindows.RequestOwnedActivation(owner,start,window);
        await Until(()=>{CheckOwner();return NativeWindows.Foreground()==window;},"SETUP_BLOCKED_ContextForeground");
        NativeWindows.CheckOwned(owner,start,window,true);target.SetFocus();
        await Until(()=>FocusWithin(target),"ContextTargetFocus");
        NativeWindows.CheckOwned(owner,start,window,true);Keyboard(0x5d); // VK_APPS; normal WPF context-menu input.
        }
        await Until(()=>Visible(openedId) is not null,"ContextMenuOpened:"+openedId);receipt(new{Phase="Opened",Menu=openedId,OwnerPid=owner.Id,OwnerStart=start,Session=owner.SessionId,EditorHwnd=window.ToInt64(),PopupHwnd=ContainingWindow(Visible(openedId)!).ToInt64()});}
        catch(Exception primary){try{await Close();}catch(Exception cleanup){throw new OwnedMenuCleanupException(primary,cleanup);}throw;}
    }
    internal async Task<AutomationElement> Leaf(string group,string scope)
    {
        if(openedId is null||Visible(openedId) is null)throw new InvalidOperationException("ContextMenuNotOpened");
        if(group is not ("Download" or "Print")||scope is not ("Selected" or "All"))throw new ArgumentException("UnknownOutputMenuRoute");
        var groupId="Editor."+group+".Menu";AutomationElement? header=null;
        await Until(()=>{header=Visible(groupId);return header?.Current.IsEnabled==true;},"OutputGroupReady:"+groupId);
        CheckElement(header!);
        if(!header!.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var pattern))throw new InvalidOperationException("OutputGroupExpansionUnavailable");
        ((ExpandCollapsePattern)pattern).Expand();
        string leafId="Editor."+group+scope;AutomationElement? leaf=null;
        await Until(()=>{leaf=Visible(leafId);return leaf is not null;},"OutputLeafVisible:"+leafId);
        CheckElement(leaf!);receipt(new{Phase="Leaf",Menu=openedId,Group=groupId,Command=leafId,Enabled=leaf!.Current.IsEnabled,PopupHwnd=ContainingWindow(leaf).ToInt64()});return leaf;
    }
    internal async Task Invoke(string surface,string group,string scope)
    {
        await Open(surface);
        Exception? primary=null;
        try{
            var leaf=await Leaf(group,scope);CheckElement(leaf);
            if(!leaf.Current.IsEnabled)throw new InvalidOperationException("OutputMenuCommandDisabled:"+leaf.Current.AutomationId);
            if(!leaf.TryGetCurrentPattern(InvokePattern.Pattern,out var invoke))throw new InvalidOperationException("OutputMenuInvokeUnavailable");
            ((InvokePattern)invoke).Invoke();
            await Until(()=>Visible(openedId!) is null,"InvokedMenuClosed");openedId=null;
        }catch(Exception error){primary=error;throw;}
        finally{try{await Close();}catch(Exception cleanup){throw new OwnedMenuCleanupException(primary,cleanup);}}
    }
    internal string[] SelectedIds()
    {
        var lane=editor.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Editor.Thumbnails"))??throw new InvalidOperationException("EditorSelectionLaneMissing");CheckElement(lane);
        if(!lane.TryGetCurrentPattern(SelectionPattern.Pattern,out var p))throw new InvalidOperationException("EditorSelectionPatternUnavailable");
        return ((SelectionPattern)p).Current.GetSelection().Select(x=>x.Current.AutomationId).Order().ToArray();
    }
    internal async Task SelectRange(string range,int expected)
    {
        await Close();CheckOwner();using var elevation=new OwnedWindowElevation(owner,start,window);
        NativeWindows.RequestOwnedActivation(owner,start,window);await Until(()=>{CheckOwner();return NativeWindows.Foreground()==window;},"SETUP_BLOCKED_RangeForeground");
        var field=editor.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Editor.PageRanges"))??throw new InvalidOperationException("EditorRangeFieldMissing");CheckElement(field);field.SetFocus();
        await Until(()=>FocusWithin(field),"EditorRangeFocus");NativeWindows.CheckOwned(owner,start,window,true);
        ((ValuePattern)field.GetCurrentPattern(ValuePattern.Pattern)).SetValue(range);Keyboard(0x0d);
        await Until(()=>SelectedIds().Length==expected,"EditorSelectionApplied");
        receipt(new{Phase="Selection",Range=range,SelectedIds=SelectedIds()});
    }
    internal async Task AssertDisabled(string group,string scope)
    {
        var leaf=await Leaf(group,scope);
        await Until(()=>!leaf.Current.IsEnabled,"GuardDisabled:"+leaf.Current.AutomationId);
        CheckElement(leaf);
        // Do not invoke a disabled action merely to manufacture an exception.
        receipt(new{Phase="GuardDisabled",Command=leaf.Current.AutomationId,Enabled=false});
    }
    internal async Task AssertCapturedDisabled(AutomationElement leaf)
    {
        // The normal toolbar action may close the popup. Observe the provider
        // admitted while visible, without reopening and recapturing a new revision.
        CheckOwner();
        if(leaf.Current.ProcessId!=owner.Id)throw new InvalidOperationException("CapturedMenuProviderOwnerMismatch");
        string id=leaf.Current.AutomationId;
        await Until(()=>{CheckOwner();if(leaf.Current.ProcessId!=owner.Id)throw new InvalidOperationException("CapturedMenuProviderOwnerMismatch");return !leaf.Current.IsEnabled;},"CapturedGuardDisabled:"+id);
        receipt(new{Phase="CapturedGuardDisabled",Command=id,Enabled=false,Offscreen=leaf.Current.IsOffscreen,PopupStillOpen=openedId is not null&&Visible(openedId) is not null});
    }
    internal async Task Close()
    {
        if(openedId is null)return;
        string id=openedId;
        if(Visible(id) is null){openedId=null;return;}
        if(fixtureClose is not null){if(owner.Id!=Environment.ProcessId)throw new InvalidOperationException("FixtureHooksCannotTargetProductProcess");await fixtureClose();await Until(()=>Visible(id) is null,"FixturePopupClosed");openedId=null;return;}
        for(int attempt=0;attempt<3&&Visible(id) is not null;attempt++){
            CheckOwner();var focus=AutomationElement.FocusedElement;
            if(focus.Current.ProcessId!=owner.Id)throw new InvalidOperationException("PopupCleanupFocusNotOwned");
            var foreground=NativeWindows.Foreground();NativeWindows.CheckOwned(owner,start,foreground,true);
            CheckElement(Visible(id)!);Keyboard(0x1b);await Task.Delay(100);
        }
        if(Visible(id) is not null)throw new InvalidOperationException("OwnedContextMenuCleanupUnconfirmed");
        receipt(new{Phase="Closed",Menu=id});openedId=null;
    }
    AutomationElement? Visible(string id)
    {
        CheckOwner();var matches=new List<AutomationElement>();
        var condition=new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty,owner.Id),new PropertyCondition(AutomationElement.AutomationIdProperty,id));
        foreach(AutomationElement top in AutomationElement.RootElement.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ProcessIdProperty,owner.Id)))
            foreach(AutomationElement item in top.FindAll(TreeScope.Subtree,condition)){
                try{var bounds=item.Current.BoundingRectangle;if(!item.Current.IsOffscreen&&!bounds.IsEmpty&&bounds.Width>0&&bounds.Height>0){CheckElement(item);var runtimeId=item.GetRuntimeId();if(!matches.Any(x=>x.GetRuntimeId().SequenceEqual(runtimeId)))matches.Add(item);}}catch(ElementNotAvailableException){}
            }
        if(matches.Count>1)throw new InvalidOperationException("AmbiguousVisibleOwnedMenuId:"+id+";runtimeIds="+string.Join(";",matches.Select(x=>string.Join(",",x.GetRuntimeId()))));
        return matches.SingleOrDefault();
    }
    void CheckOwner()=>NativeWindows.CheckOwned(owner,start,window,false);
    void CheckElement(AutomationElement item)
    {
        CheckOwner();if(item.Current.ProcessId!=owner.Id)throw new InvalidOperationException("PopupElementOwnerMismatch");
        var hwnd=ContainingWindow(item);NativeWindows.CheckOwned(owner,start,hwnd,false);
    }
    static IntPtr ContainingWindow(AutomationElement item)
    {
        for(int depth=0;depth<40;depth++){
            if(item.Current.NativeWindowHandle!=0)return new(item.Current.NativeWindowHandle);
            item=TreeWalker.RawViewWalker.GetParent(item)??throw new InvalidOperationException("PopupNativeOwnerUnavailable");
        }throw new InvalidOperationException("PopupNativeOwnerDepthBound");
    }
    bool FocusWithin(AutomationElement target)
    {
        var focus=AutomationElement.FocusedElement;var expected=target.GetRuntimeId();
        for(int depth=0;depth<40&&focus is not null;depth++){
            if(focus.Current.ProcessId!=owner.Id)return false;
            if(focus.GetRuntimeId().SequenceEqual(expected))return true;
            focus=TreeWalker.RawViewWalker.GetParent(focus);
        }return false;
    }
    static async Task Until(Func<bool> predicate,string name)
    {
        var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<5000){if(predicate())return;await Task.Delay(40);}
        if(name.StartsWith("SETUP_BLOCKED_",StringComparison.Ordinal))throw new SetupBlockedException(name);
        throw new TimeoutException(name);
    }
    static void Keyboard(ushort key)
    {
        Input[] inputs=[new(){Type=1,Data=new(){Keyboard=new(){Key=key}}},new(){Type=1,Data=new(){Keyboard=new(){Key=key,Flags=2}}}];
        uint sent=SendInput(2,inputs,Marshal.SizeOf<Input>());
        if(sent!=2){if(sent==1)SendInput(1,[inputs[1]],Marshal.SizeOf<Input>());throw new InvalidOperationException("OwnedContextKeyboardInjectionDenied");}
    }
    [StructLayout(LayoutKind.Sequential)]struct Input{public uint Type;public InputUnion Data;}
    [StructLayout(LayoutKind.Explicit)]struct InputUnion{[FieldOffset(0)]public KeyboardInput Keyboard;[FieldOffset(0)]public MouseInput Mouse;}
    [StructLayout(LayoutKind.Sequential)]struct KeyboardInput{public ushort Key,Scan;public uint Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)]struct MouseInput{public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
    [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,Input[] inputs,int size);
}
internal sealed class OwnedMenuCleanupException(Exception? primary,Exception cleanup):AggregateException("OwnedPopupCleanupUnconfirmed",primary is null?[cleanup]:[primary,cleanup])
{internal Exception? Primary {get;}=primary;internal Exception Cleanup {get;}=cleanup;}
