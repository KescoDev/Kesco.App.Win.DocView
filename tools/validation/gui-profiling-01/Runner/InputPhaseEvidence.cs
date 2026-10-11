using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

internal sealed record InputPhaseEvidence(string Phase,long Ticks,bool Known,string Reason,int OwnerPid,long OwnerStart,int Session,long Window,long Foreground,uint Dpi,object? Monitor,object? NativeWindow,long Hit,uint HitPid,long Capture,uint CapturePid,long NativeFocus,int? UiaFocusPid,string? UiaFocusId,bool? TargetHasKeyboardFocus,object? TargetGeometry,Point? RequestedPoint=null,Point? CursorPoint=null);
internal static class InputEvidence
{
    internal static object CloseState(IntPtr window)
    {
        uint thread = NativeWindows.GetWindowThreadProcessId(window, out uint pid);
        var gui = new GuiInfo { Size = (uint)Marshal.SizeOf<GuiInfo>() };
        bool known = GetGUIThreadInfo(thread, ref gui);
        return new { Known = known, Error = known ? 0 : Marshal.GetLastWin32Error(), Thread = thread,
            Pid = pid, Flags = gui.Flags, Capture = gui.Capture.ToInt64(), MenuOwner = gui.MenuOwner.ToInt64(),
            MoveSize = gui.MoveSize.ToInt64(), Focus = gui.Focus.ToInt64(), MonotonicTicks = Stopwatch.GetTimestamp() };
    }
    internal static InputPhaseEvidence Read(string phase,Process owner,long start,IntPtr window,Point point,AutomationElement? target)
    {
        try{
            uint thread=NativeWindows.GetWindowThreadProcessId(window,out _);
            var gui=new GuiInfo{Size=(uint)Marshal.SizeOf<GuiInfo>()};bool known=GetGUIThreadInfo(thread,ref gui);
            var monitor=new MonitorInfo{Size=(uint)Marshal.SizeOf<MonitorInfo>()};bool monitorKnown=GetMonitorInfo(MonitorFromWindow(window,2),ref monitor);
            bool rectKnown=GetWindowRect(window,out var rect);
            var hit=WindowFromPoint(new NativePoint{X=(int)Math.Round(point.X),Y=(int)Math.Round(point.Y)});NativeWindows.GetWindowThreadProcessId(hit,out uint hitPid);
            NativeWindows.GetWindowThreadProcessId(gui.Capture,out uint capturePid);
            int? focusPid=null;string? focusId=null;try{var focus=AutomationElement.FocusedElement;focusPid=focus.Current.ProcessId;if(focusPid==owner.Id)focusId=focus.Current.AutomationId;}catch{}
            Point? cursor=GetCursorPos(out var p)?new Point(p.X,p.Y):null;
            return new(phase,Stopwatch.GetTimestamp(),known,known?"":"GetGUIThreadInfoFailed:"+Marshal.GetLastWin32Error(),owner.Id,start,owner.SessionId,window.ToInt64(),NativeWindows.Foreground().ToInt64(),NativeWindows.GetDpiForWindow(window),monitorKnown?new{monitor.Bounds.Left,monitor.Bounds.Top,monitor.Bounds.Right,monitor.Bounds.Bottom}:null,rectKnown?new{rect.Left,rect.Top,rect.Right,rect.Bottom}:null,hit.ToInt64(),hitPid,gui.Capture.ToInt64(),capturePid,gui.Focus.ToInt64(),focusPid,focusId,target?.Current.HasKeyboardFocus,target?.Current.BoundingRectangle,point,cursor);
        }catch(Exception error){return new(phase,Stopwatch.GetTimestamp(),false,error.GetType().Name,owner.Id,start,owner.SessionId,window.ToInt64(),0,0,null,null,0,0,0,0,0,null,null,null,null);}
    }
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct NativePoint{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]struct GuiInfo{public uint Size,Flags;public IntPtr Active,Focus,Capture,MenuOwner,MoveSize,Caret;public Rect CaretRect;}
    [StructLayout(LayoutKind.Sequential)]struct MonitorInfo{public uint Size;public Rect Bounds,Work;public uint Flags;}
    [DllImport("user32.dll",SetLastError=true)]static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")]static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Auto)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
}
