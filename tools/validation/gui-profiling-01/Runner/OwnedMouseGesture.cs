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
        var activation=Stopwatch.StartNew();
        while(NativeWindows.Foreground()!=window&&activation.ElapsedMilliseconds<1500){OwnedInput.Check(owner,start,window,false);await Task.Delay(25);}
        NativeWindows.ActivateOwned(owner,start,window);
        OwnedInput.Check(owner,start,window,true);
        if(!GetCursorPos(out var saved))throw new InvalidOperationException("CursorSnapshotFailed");
        void CheckHit(Point point){var target=WindowFromPoint(new PointNative{X=(int)Math.Round(point.X),Y=(int)Math.Round(point.Y)});var top=GetAncestor(target,2);NativeWindows.GetWindowThreadProcessId(target,out uint pid);if(target==IntPtr.Zero||pid!=owner.Id||top!=window)throw new InvalidOperationException($"InputHitTestTargetMismatch; x={point.X:F2}; y={point.Y:F2}; hit={target.ToInt64()}; root={top.ToInt64()}; expected={window.ToInt64()}; hitOwnProcess={pid==owner.Id}");}
        bool held=false;long began=0,released=0;int deltas=0;var phases=new List<InputPhaseEvidence>();
        try
        {
            phases.Add(InputEvidence.Read("Admission",owner,start,window,from,focusTarget));
            CheckHit(from);Move(from);OwnedInput.Check(owner,start,window,true);CheckHit(from);
            if(focusTarget is not null){
                var expected=focusTarget.GetRuntimeId();var hit=AutomationElement.FromPoint(from);var current=hit;bool matched=false;
                for(int depth=0;current is not null&&depth<32;depth++){
                    if(current.Current.ProcessId!=owner.Id)break;
                    if(current.GetRuntimeId().SequenceEqual(expected)){matched=true;break;}
                    current=TreeWalker.RawViewWalker.GetParent(current);
                }
                if(!matched)throw new InvalidOperationException("InputHitTestControlMismatch; expectedClass="+focusTarget.Current.ClassName+"; hitClass="+hit.Current.ClassName+"; hitAutomationId="+hit.Current.AutomationId);
            }
            Button(0x0002);held=true;began=Stopwatch.GetTimestamp();
            await Task.Delay(40);phases.Add(InputEvidence.Read("Pressed",owner,start,window,from,focusTarget));
            // Long hold without movement is a distinct phase; debounce alone can fire here.
            await Task.Delay(holdMs);OwnedInput.Check(owner,start,window,true);
            phases.Add(InputEvidence.Read("HeldWithoutMovement",owner,start,window,from,focusTarget));
            for(int i=1;i<=12;i++){
                OwnedInput.Check(owner,start,window,true);
                var point=new Point(from.X+(to.X-from.X)*i/12,from.Y+(to.Y-from.Y)*i/12);
                CheckHit(point);Move(point);deltas++;await Task.Delay(25);
                phases.Add(InputEvidence.Read("Delta"+i,owner,start,window,point,focusTarget));
            }
            if(cancel){OwnedInput.Check(owner,start,window,true);phases.Add(InputEvidence.Read("BeforeEscape",owner,start,window,to,focusTarget));Escape();await Task.Delay(50);phases.Add(InputEvidence.Read("AfterEscape",owner,start,window,to,focusTarget));}
            OwnedInput.Check(owner,start,window,true);Button(0x0004);held=false;released=Stopwatch.GetTimestamp();
            phases.Add(InputEvidence.Read("Released",owner,start,window,to,focusTarget));
            return new(began,released,Stopwatch.Frequency,Stopwatch.GetElapsedTime(began,released).TotalMilliseconds,deltas,cancel,"Physical cursor movement and SendInput mouse; checked exact PID/start/session/window/foreground before each input; owned HWND temporarily topmost, original style restored on scope exit",phases);
        }
        catch(Exception error){phases.Add(InputEvidence.Read("Interrupted",owner,start,window,to,focusTarget));throw new GestureFailureException(error,new(began,released,Stopwatch.Frequency,began==0?0:Stopwatch.GetElapsedTime(began).TotalMilliseconds,deltas,cancel,"Interrupted physical gesture; HoldStartTicks=0 means no button press; release is guaranteed in finally",phases));}
        finally
        {
            // Release only the button we pressed even after ownership loss. Never issue a new click/move to a foreign window.
            if(held)Button(0x0004);
            try{OwnedInput.Check(owner,start,window,true);SetCursorPos(saved.X,saved.Y);}catch{}
        }
    }
    static void Move(Point p){if(!SetCursorPos((int)Math.Round(p.X),(int)Math.Round(p.Y)))throw new InvalidOperationException("CursorMoveFailed");}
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
}
internal sealed record GestureReceipt(long HoldStartTicks,long ReleaseTicks,long Frequency,double HoldMilliseconds,int Deltas,bool Canceled,string InputMethod,IReadOnlyList<InputPhaseEvidence>? Phases=null);
internal sealed class GestureFailureException(Exception inner,GestureReceipt receipt):Exception(inner.GetType().Name+":"+inner.Message,inner){internal GestureReceipt Receipt {get;}=receipt;}
