using System.ComponentModel;
using System.Diagnostics;

internal sealed record OwnedCleanupResult(int Id, long StartUtcTicks, bool Exited, string Verification);

internal static class OwnedCleanupVerifier
{
    // Read-only verification after closing the owned kill-on-close job. Never kill by PID here.
    internal static OwnedCleanupResult Verify(int id, long startTicks, int deadlineMs = 5000,
        Func<int, long, bool>? readState = null, Action? delay = null)
    {
        readState ??= (pid, start) =>
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited || process.StartTime.ToUniversalTime().Ticks != start || process.WaitForExit(100);
        };
        delay ??= () => Thread.Sleep(50);
        string verification = "StillRunning";
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < deadlineMs)
        {
            try { if (readState(id, startTicks)) return new(id, startTicks, true, "ExitedOrPidReused"); }
            catch (ArgumentException) { return new(id, startTicks, true, "PidAbsent"); }
            catch (Win32Exception) { verification = "MetadataUnreadableAfterJobClose"; }
            catch (InvalidOperationException) { verification = "MetadataRacedExitAfterJobClose"; }
            delay();
        }
        return new(id, startTicks, false, verification);
    }

    internal static int SelfTest()
    {
        int calls = 0;
        var raced = Verify(123, 456, 1000, (_, _) => { if (++calls < 3) throw new Win32Exception(5); throw new ArgumentException(); }, () => { });
        if (!raced.Exited || calls != 3) throw new InvalidOperationException("Transient metadata access failure lost the cleanup receipt");
        var unreadable = Verify(123, 456, 10, (_, _) => throw new Win32Exception(5), () => Thread.Sleep(1));
        if (unreadable.Exited || unreadable.Verification != "MetadataUnreadableAfterJobClose") throw new InvalidOperationException("Unreadable metadata became false cleanup success");
        var replaced = Verify(123, 456, 1000, (_, _) => true);
        if (!replaced.Exited) throw new InvalidOperationException("Exited/reused PID verification failed");
        Console.WriteLine("PASS: transient metadata failure retried; terminal unreadable PID stays unverified; exited/reused PID accepted; verifier has no termination action");
        return 0;
    }
}
