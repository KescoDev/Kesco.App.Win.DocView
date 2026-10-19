using System.Runtime.ExceptionServices;

namespace DocView.Browser.LegacyHost;

/// <summary>
/// Captures the first security failure before a reverse COM callback can translate it to an HRESULT.
/// An observed exception may subsequently be handled; this is not a fatal-error classification.
/// </summary>
internal static class LegacySecurityObservation60
{
    private static int recorded;

    internal static void OnFirstChance(object? sender, FirstChanceExceptionEventArgs args)
    {
        if (args.Exception.HResult != unchecked((int)0x8013150A)
            || Interlocked.CompareExchange(ref recorded, 1, 0) != 0) return;

        // Set the latch before logging: a security error in the logger must not recurse.
        LegacyHostFatal59.Record("FirstChanceSecurityObserved_NotNecessarilyFatal", args.Exception,
            Environment.StackTrace);
    }
}
