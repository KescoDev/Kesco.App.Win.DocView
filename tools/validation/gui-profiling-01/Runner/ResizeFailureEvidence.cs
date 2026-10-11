using System.Text.Json;

// Additive machine-readable failure channel: a cleanup exception cannot replace
// the gesture or state assertion in the stored receipt.
internal sealed record ResizeFailureEvidence(string Primary, string[] StateAssertions, string Cleanup)
{
    internal static ResizeFailureEvidence Capture(string primary, IEnumerable<string> assertions, string cleanup)
        => new(primary, assertions.ToArray(), cleanup);

    internal static int SelfTest()
    {
        // Inject the three distinct failures that can arrive during a failed drag.
        string primary="",cleanup="";var assertions=new List<string>();
        try { throw new TimeoutException("GestureDeadline"); }
        catch(Exception error) { primary=error.GetType().Name+":"+error.Message; }
        finally {
            assertions.Add("OriginalSelectionLost");
            try { throw new InvalidOperationException("RestorationDeadline"); }
            catch(Exception error) { cleanup=error.GetType().Name+":"+error.Message; }
        }
        var stored=JsonSerializer.Deserialize<ResizeFailureEvidence>(JsonSerializer.Serialize(Capture(primary,assertions,cleanup)))!;
        assertions.Clear();
        if(stored.Primary!="TimeoutException:GestureDeadline"||stored.Cleanup!="InvalidOperationException:RestorationDeadline"||!stored.StateAssertions.SequenceEqual(new[]{"OriginalSelectionLost"}))
            throw new InvalidOperationException("Simultaneous gesture/state/cleanup failure evidence was overwritten");
        Console.WriteLine("PASS injected primary/state/cleanup failures survive serialization independently; not a physical GUI failure injection");
        return 0;
    }
}
