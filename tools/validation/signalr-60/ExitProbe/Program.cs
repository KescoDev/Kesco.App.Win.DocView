// Synthetic termination without a managed throw. Validates external capture only.
await Task.Delay(TimeSpan.FromSeconds(args.Length == 0 ? 4 : int.Parse(args[0])));
if(args.Length > 1 && args[1] == "access-violation") NativeFault.FillMemory(0, 1, 0x42);
Environment.Exit(unchecked((int)0x8013150A));

internal static class NativeFault
{
    [System.Runtime.InteropServices.DllImport("ntdll.dll", EntryPoint="RtlFillMemory")]
    internal static extern void FillMemory(nint destination, nuint length, byte value);
}
