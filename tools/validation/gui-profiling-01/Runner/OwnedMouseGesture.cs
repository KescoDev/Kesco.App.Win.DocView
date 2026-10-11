using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

internal static class OwnedMouseGesture
{
    internal static async Task<GestureReceipt> Run(Process owner,long start,IntPtr window,Point from,Point to,bool cancel,int holdMs=1500,AutomationElement? focusTarget=null)
    {
        // UIA activation can be asynchronous. Wait for the exact owned HWND before any physical input.
        OwnedInput.Check(owner,start,window,false);
        using var elevation=new OwnedWindowElevation(owner,start,window);
        var focus=focusTarget??AutomationElement.FromHandle(window);
        if(focus.Current.ProcessId!=owner.Id)throw new InvalidOperationException("InputFocusOwnerMismatch");
        focus.SetFocus();
        NativeWindows.RequestOwnedActivation(owner,start,window);
        var activation=Stopwatch.StartNew();
        while(NativeWindows.Foreground()!=window&&activation.ElapsedMilliseconds<1500){OwnedInput.Check(owner,start,window,false);await Task.Delay(25);}
        OwnedInput.Check(owner,start,window,false);
        if(NativeWindows.Foreground()!=window)throw new SetupBlockedException($"PhysicalForegroundNotAdmitted; expected={window.ToInt64()}; actual={NativeWindows.Foreground().ToInt64()}; ownPid={owner.Id}; session={owner.SessionId}; no press sent");
        if(!GetCursorPos(out var saved))throw new InvalidOperationException("CursorSnapshotFailed");
        void CheckHit(Point point){var target=WindowFromPoint(new PointNative{X=(int)Math.Round(point.X),Y=(int)Math.Round(point.Y)});var top=GetAncestor(target,2);NativeWindows.GetWindowThreadProcessId(target,out uint pid);if(target==IntPtr.Zero||pid!=owner.Id||top!=window)throw new InvalidOperationException($"InputHitTestTargetMismatch; x={point.X:F2}; y={point.Y:F2}; hit={target.ToInt64()}; root={top.ToInt64()}; expected={window.ToInt64()}; hitOwnProcess={pid==owner.Id}");}
        bool held=false;long began=0,released=0;int deltas=0;var phases=new List<InputPhaseEvidence>();var deliveries=new List<InputDeliveryEvidence>();
        async Task Delivered(string phase,Point point){
            var timer=Stopwatch.StartNew();int x=(int)Math.Round(point.X),y=(int)Math.Round(point.Y);PointNative actual=default;bool known=false;double? stableSince=null;int reversals=0;
            do{
                OwnedInput.Check(owner,start,window,true);
                known=GetCursorPos(out actual);
                if(known&&actual.X==x&&actual.Y==y){
                    stableSince??=timer.Elapsed.TotalMilliseconds;
                    if(timer.Elapsed.TotalMilliseconds-stableSince>=100){deliveries.Add(new(phase,x,y,actual.X,actual.Y,timer.Elapsed.TotalMilliseconds,true,100,reversals));return;}
                }else{if(stableSince is not null)reversals++;stableSince=null;}
                await Task.Delay(10);
            }while(timer.ElapsedMilliseconds<1500);
            deliveries.Add(new(phase,x,y,known?actual.X:null,known?actual.Y:null,timer.Elapsed.TotalMilliseconds,false,100,reversals));
            throw new SetupBlockedException("InjectedCursorPositionNotDelivered:"+phase+"; no input resend");
        }
        try
        {
            phases.Add(InputEvidence.Read("Admission",owner,start,window,from,focusTarget));
            CheckHit(from);Move(from);await Delivered("PositionBeforePress",from);OwnedInput.Check(owner,start,window,true);CheckHit(from);
            if(focusTarget is not null){
                var expected=focusTarget.GetRuntimeId();var hit=AutomationElement.FromPoint(from);var current=hit;bool matched=false;
                for(int depth=0;current is not null&&depth<32;depth++){
                    if(current.Current.ProcessId!=owner.Id)break;
                    if(current.GetRuntimeId().SequenceEqual(expected)){matched=true;break;}
                    current=TreeWalker.RawViewWalker.GetParent(current);
                }
                if(!matched)throw new InvalidOperationException("InputHitTestControlMismatch; expectedClass="+focusTarget.Current.ClassName+"; hitClass="+hit.Current.ClassName+"; hitAutomationId="+hit.Current.AutomationId);
            }
            // Include the position in the button event itself; cursor relocation and queued
            // WPF input processing must not turn the click into an adjacent-control click.
            Move(from,0x0002);held=true;began=Stopwatch.GetTimestamp();
            var admission=Stopwatch.StartNew();InputPhaseEvidence pressed;
            do{
                OwnedInput.Check(owner,start,window,true);
                pressed=InputEvidence.Read("Pressed",owner,start,window,from,focusTarget);
                if(HasCapture(pressed,focusTarget is not null))break;
                await Task.Delay(25);
            }while(admission.ElapsedMilliseconds<1500);
            phases.Add(pressed);
            if(!HasCapture(pressed,focusTarget is not null))throw new SetupBlockedException("MouseDownDidNotCaptureExactTarget; no drag movement was sent");
            admission.Stop();
            // Long hold without movement is a distinct phase; debounce alone can fire here.
            await Task.Delay(holdMs);OwnedInput.Check(owner,start,window,true);
            phases.Add(InputEvidence.Read("HeldWithoutMovement",owner,start,window,from,focusTarget));
            for(int i=1;i<=12;i++){
                OwnedInput.Check(owner,start,window,true);
                var capture=InputEvidence.Read("BeforeDelta"+i,owner,start,window,from,focusTarget);
                if(!HasCapture(capture,focusTarget is not null)){phases.Add(capture);throw new InvalidOperationException("AdmittedGestureLostCaptureOrTargetFocusBeforeMove");}
                var point=new Point(from.X+(to.X-from.X)*i/12,from.Y+(to.Y-from.Y)*i/12);
                // SendInput acknowledges insertion, not cursor delivery. On the real
                // stand a fixed 25ms delay left the cursor one delta behind at release.
                // Observe this one injected move arriving; never resend or compensate.
                CheckHit(point);Move(point);deltas++;await Delivered("Delta"+i,point);await Task.Delay(25);
                phases.Add(InputEvidence.Read("Delta"+i,owner,start,window,point,focusTarget));
            }
            if(cancel){OwnedInput.Check(owner,start,window,true);phases.Add(InputEvidence.Read("BeforeEscape",owner,start,window,to,focusTarget));Escape();await Task.Delay(50);phases.Add(InputEvidence.Read("AfterEscape",owner,start,window,to,focusTarget));}
            OwnedInput.Check(owner,start,window,true);Button(0x0004);held=false;released=Stopwatch.GetTimestamp();
            // A following gesture must not race the previous queued mouse-up. This is
            // one release plus bounded observation, never another press/retry.
            var drain=Stopwatch.StartNew();InputPhaseEvidence ended;
            do{ended=InputEvidence.Read("Released",owner,start,window,to,focusTarget);if(ended.Known&&ended.Capture==0)break;await Task.Delay(25);}while(drain.ElapsedMilliseconds<1500);
            phases.Add(ended);if(!ended.Known||ended.Capture!=0)throw new InvalidOperationException("OwnedMouseReleaseDidNotDrainCapture");
            drain.Stop();
            return new(began,released,Stopwatch.Frequency,Stopwatch.GetElapsedTime(began,released).TotalMilliseconds,deltas,cancel,"Absolute virtual-desktop SendInput; each injected coordinate observed delivered before next move/release; exact owned capture/focus admitted; no input resends",phases,holdMs,admission.Elapsed.TotalMilliseconds,drain.Elapsed.TotalMilliseconds,deliveries);
        }
        catch(Exception error){phases.Add(InputEvidence.Read("Interrupted",owner,start,window,to,focusTarget));throw new GestureFailureException(error,new(began,released,Stopwatch.Frequency,began==0?0:Stopwatch.GetElapsedTime(began).TotalMilliseconds,deltas,cancel,"Interrupted physical gesture; HoldStartTicks=0 means no button press; release is guaranteed in finally",phases,InputDelivery:deliveries));}
        finally
        {
            // Release only the button we pressed even after ownership loss. Never issue a new click/move to a foreign window.
            if(held)Button(0x0004);
            try{OwnedInput.Check(owner,start,window,true);SetCursorPos(saved.X,saved.Y);}catch{}
        }
    }
    internal static bool HasCapture(InputPhaseEvidence value,bool requireTargetFocus)=>value.Known&&value.Foreground==value.Window&&value.Capture==value.Window&&value.CapturePid==value.OwnerPid&&(!requireTargetFocus||(value.TargetHasKeyboardFocus==true&&value.UiaFocusPid==value.OwnerPid));
    static void Move(Point p,uint button=0){
        int left=GetSystemMetrics(76),top=GetSystemMetrics(77),width=GetSystemMetrics(78),height=GetSystemMetrics(79);
        if(width<=0||height<=0||p.X<left||p.Y<top||p.X>=left+width||p.Y>=top+height)throw new InvalidOperationException("InputOutsideKnownVirtualDesktop");
        int x=(int)Math.Clamp(Math.Floor((Math.Round(p.X)-left+.5)*65536d/width),0,65535),y=(int)Math.Clamp(Math.Floor((Math.Round(p.Y)-top+.5)*65536d/height),0,65535);
        var input=new Input{Type=0,Data=new MouseUnion{Mouse=new MouseInput{X=x,Y=y,Flags=0x0001|0x2000|0x4000|0x8000|button}}};
        if(SendInput(1,[input],Marshal.SizeOf<Input>())!=1)throw new InvalidOperationException("OwnedAbsoluteMouseInjectionDenied");
    }
    static void Button(uint flag){var input=new Input{Type=0,Data=new MouseUnion{Mouse=new MouseInput{Flags=flag}}};if(SendInput(1,[input],Marshal.SizeOf<Input>())!=1)throw new InvalidOperationException("OwnedMouseInjectionDenied");}
    static void Escape(){var down=new Input{Type=1,Data=new MouseUnion{Keyboard=new KeyboardInput{VirtualKey=0x1b}}};var up=new Input{Type=1,Data=new MouseUnion{Keyboard=new KeyboardInput{VirtualKey=0x1b,Flags=2}}};uint inserted=SendInput(2,[down,up],Marshal.SizeOf<Input>());if(inserted!=2){if(inserted==1)SendInput(1,[up],Marshal.SizeOf<Input>());throw new InvalidOperationException("OwnedEscapeInjectionDenied");}}
    [StructLayout(LayoutKind.Sequential)]struct PointNative{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]struct Input{public uint Type;public MouseUnion Data;}
    [StructLayout(LayoutKind.Explicit)]struct MouseUnion{[FieldOffset(0)]public MouseInput Mouse;[FieldOffset(0)]public KeyboardInput Keyboard;}
    [StructLayout(LayoutKind.Sequential)]struct KeyboardInput{public ushort VirtualKey,ScanCode;public uint Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)]struct MouseInput{public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
    [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,Input[] inputs,int size);
    [DllImport("user32.dll",SetLastError=true)]static extern bool GetCursorPos(out PointNative p);
    [DllImport("user32.dll",SetLastError=true)]static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(PointNative point);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")]static extern int GetSystemMetrics(int index);
}
internal sealed record GestureReceipt(long HoldStartTicks,long ReleaseTicks,long Frequency,double HoldMilliseconds,int Deltas,bool Canceled,string InputMethod,IReadOnlyList<InputPhaseEvidence>? Phases=null,int? IntentionalHoldMilliseconds=null,double? CaptureAdmissionMilliseconds=null,double? ReleaseDrainMilliseconds=null,IReadOnlyList<InputDeliveryEvidence>? InputDelivery=null);
internal sealed record InputDeliveryEvidence(string Phase,int RequestedX,int RequestedY,int? ActualX,int? ActualY,double WaitMilliseconds,bool Delivered,int StableMilliseconds,int ObservedReversals);
internal sealed class GestureFailureException(Exception inner,GestureReceipt receipt):Exception(inner.GetType().Name+":"+inner.Message,inner){internal GestureReceipt Receipt {get;}=receipt;}
