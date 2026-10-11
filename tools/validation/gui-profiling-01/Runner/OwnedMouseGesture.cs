using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

internal static class OwnedMouseGesture
{
    internal static async Task<GestureReceipt> Run(Process owner,long start,IntPtr window,Point from,Point to,bool cancel,int holdMs=500)
    {
        NativeWindows.ActivateOwned(owner,start,window);
        OwnedInput.Check(owner,start,window,true);
        if(!GetCursorPos(out var saved))throw new InvalidOperationException("CursorSnapshotFailed");
        bool held=false;long began=0,released=0;int deltas=0;
        try
        {
            Move(from);OwnedInput.Check(owner,start,window,true);Button(0x0002);held=true;began=Stopwatch.GetTimestamp();
            // Long hold without movement is a distinct phase; debounce alone can fire here.
            await Task.Delay(holdMs);OwnedInput.Check(owner,start,window,true);
            for(int i=1;i<=12;i++){
                OwnedInput.Check(owner,start,window,true);
                Move(new(from.X+(to.X-from.X)*i/12,from.Y+(to.Y-from.Y)*i/12));deltas++;await Task.Delay(25);
            }
            if(cancel){OwnedInput.Check(owner,start,window,true);NativeWindows.Key(window,0x1b);await Task.Delay(50);}
            OwnedInput.Check(owner,start,window,true);Button(0x0004);held=false;released=Stopwatch.GetTimestamp();
            return new(began,released,Stopwatch.Frequency,Stopwatch.GetElapsedTime(began,released).TotalMilliseconds,deltas,cancel,"Physical cursor movement and SendInput mouse; checked exact PID/start/session/window/foreground before each input");
        }
        finally
        {
            // Release only the button we pressed even after ownership loss. Never issue a new click/move to a foreign window.
            if(held)Button(0x0004);
            try{OwnedInput.Check(owner,start,window,true);SetCursorPos(saved.X,saved.Y);}catch{}
        }
    }
    static void Move(Point p){if(!SetCursorPos((int)Math.Round(p.X),(int)Math.Round(p.Y)))throw new InvalidOperationException("CursorMoveFailed");}
    static void Button(uint flag){var input=new Input{Type=0,Data=new MouseUnion{Mouse=new MouseInput{Flags=flag}}};if(SendInput(1,[input],Marshal.SizeOf<Input>())!=1)throw new InvalidOperationException("OwnedMouseInjectionDenied");}
    [StructLayout(LayoutKind.Sequential)]struct PointNative{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]struct Input{public uint Type;public MouseUnion Data;}
    [StructLayout(LayoutKind.Explicit)]struct MouseUnion{[FieldOffset(0)]public MouseInput Mouse;}
    [StructLayout(LayoutKind.Sequential)]struct MouseInput{public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra;}
    [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,Input[] inputs,int size);
    [DllImport("user32.dll",SetLastError=true)]static extern bool GetCursorPos(out PointNative p);
    [DllImport("user32.dll",SetLastError=true)]static extern bool SetCursorPos(int x,int y);
}
internal sealed record GestureReceipt(long HoldStartTicks,long ReleaseTicks,long Frequency,double HoldMilliseconds,int Deltas,bool Canceled,string InputMethod);
