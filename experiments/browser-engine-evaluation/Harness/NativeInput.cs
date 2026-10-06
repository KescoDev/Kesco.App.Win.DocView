using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DocView.BrowserEvaluation;

/// <summary>Probe-only single-character keyboard check; refuses input unless our own evaluation window is foreground.</summary>
internal static class NativeInput
{
    internal static (bool Sent, string Code, int NativeError) SendSyntheticCharacter(Window owner, char character)
    {
        IntPtr handle = new WindowInteropHelper(owner).Handle;
        if (handle == IntPtr.Zero || GetForegroundWindow() != handle) return (false, "OwnWindowNotForeground", 0);
        Input[] inputs = [new() { Type = 1, Key = new() { Scan = character, Flags = 4 } }, new() { Type = 1, Key = new() { Scan = character, Flags = 6 } }];
        uint sent = SendInput(2, inputs, Marshal.SizeOf<Input>());
        return (sent == 2, sent == 2 ? "Sent" : "NativeInputUnavailable", Marshal.GetLastPInvokeError());
    }
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public Keyboard Key; }
    [StructLayout(LayoutKind.Sequential)] private struct Keyboard { public ushort VirtualKey, Scan; public uint Flags, Time; public nuint Extra; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] input, int size);
}
